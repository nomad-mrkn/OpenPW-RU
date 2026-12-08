using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;
using OpenRA;
using OpenRA.Effects;
using OpenRA.Graphics;
using OpenRA.Mods.Common.Traits;
using OpenRA.Primitives;
using OpenRA.Traits;

sealed class NativeAppearanceProbe : IEffect
{
	internal sealed record Fixture(Actor Actor, int StockType, int[] Families);

	static readonly FieldInfo Prepared = typeof(WorldRenderer).GetField("preparedRenderables", BindingFlags.Instance | BindingFlags.NonPublic);

	readonly Fixture[] fixtures;
	readonly Type damageType;
	readonly Action<Actor, int> setHP;
	readonly Action complete;
	readonly string output;
	readonly Stopwatch elapsed = Stopwatch.StartNew();
	readonly HashSet<int> phases = [];
	readonly Dictionary<Size, Sheet> copies = [];
	int band = 1;
	int firstTick = -1;

	public NativeAppearanceProbe(Fixture[] fixtures, Type damageType, Action<Actor, int> setHP, Action complete, string output)
	{
		this.fixtures = fixtures;
		this.damageType = damageType;
		this.setHP = setHP;
		this.complete = complete;
		this.output = output;
		Directory.CreateDirectory(output);
	}

	void IEffect.Tick(World world)
	{
		if (firstTick < 0 || phases.Count == 21)
		{
			if (firstTick >= 0 && ++band > 3)
			{
				foreach (var sheet in copies.Values)
					sheet.Dispose();
				world.AddFrameEndTask(w => w.Remove(this));
				complete();
				return;
			}

			firstTick = world.WorldTick;
			phases.Clear();
			foreach (var fixture in fixtures)
			{
				var max = fixture.Actor.Trait<Health>().MaxHP;
				setHP(fixture.Actor, max - band * (max / 4) - 1);
			}
		}

		if (world.WorldTick - firstTick > 210)
			throw new InvalidOperationException($"Native appearance band {band} missed phases: {string.Join(",", Enumerable.Range(0, 21).Except(phases))}");
	}

	IEnumerable<IRenderable> IEffect.Render(WorldRenderer wr)
	{
		var tick = wr.World.WorldTick;
		var phase = tick / 2 % 21;
		if (firstTick >= 0 && band <= 3 && !phases.Contains(phase))
			yield return new DrawProbe(this, phase, tick);
	}

	void WrapDraws(WorldRenderer wr, int phase, int tick)
	{
		if (wr.Viewport.Zoom != 1f || Game.Renderer.WorldDownscaleFactor != 1)
			throw new InvalidOperationException("Sample with one framebuffer pixel per native source pixel.");

		// Wrap the selected draws in the already sorted render list, so the
		// captures include the real terrain, body and any earlier anchors.
		var renderables = (List<IFinalizedRenderable>)Prepared.GetValue(wr);
		var time = elapsed.Elapsed.TotalMilliseconds;
		foreach (var fixture in fixtures)
		{
			var actor = fixture.Actor;
			var damage = (IRender)actor.TraitsImplementing<object>().Single(t => t.GetType() == damageType);
			var overlay = damage.Render(actor, wr).ToArray();
			if (overlay.Length != fixture.Families.Length)
				throw new InvalidOperationException($"Unexpected anchor count for {actor.Info.Name}");

			var origin = wr.ScreenPxPosition(wr.World.Map.CenterOfCell(actor.Location) - new WVec(512, 512, 0));
			var previousIndex = -1;
			for (var ordinal = 0; ordinal < overlay.Length; ordinal++)
			{
				var frame = (IFinalizedRenderable)overlay[ordinal];
				var index = renderables.IndexOf(frame);
				if (index <= previousIndex)
					throw new InvalidOperationException($"Missing or out-of-order draw for {actor.Info.Name} anchor {ordinal}");
				previousIndex = index;
				var actual = renderables[index];
				var bounds = actual.ScreenBounds(wr);
				var point = wr.ScreenPxPosition(overlay[ordinal].Pos);
				var family = fixture.Families[ordinal];
				var native = actual.GetType().GetProperty("Frame").GetValue(actual);
				var sprite = (Sprite)native.GetType().GetProperty("Sprite").GetValue(native);
				var position = bounds.Location - wr.Viewport.TopLeft;
				var box = new Rectangle(position, bounds.Size);
				if (!new Rectangle(int2.Zero, wr.Viewport.ViewportSize).Contains(box))
					throw new InvalidOperationException($"Offscreen sample for {actor.Info.Name} anchor {ordinal}");

				var actorOrdinal = ordinal;
				renderables[index] = new CaptureDraw(actual, () =>
				{
					var bytes = Read(box);
					var record = new
					{
						actor = actor.Info.Name, stockType = fixture.StockType,
						hp = actor.Trait<Health>().HP, maxHP = actor.Trait<Health>().MaxHP,
						band, phase, tick, time, ordinal = actorOrdinal, family,
						mode = (bool)actual.GetType().GetProperty("Darken").GetValue(actual) ? 6 : 4,
						member = 41 + 64 * family + 21 * (band - 1) + phase,
						anchor = new[] { point.X - origin.X, point.Y - origin.Y },
						offset = new[] { bounds.X - point.X, bounds.Y - point.Y },
						size = new[] { box.Width, box.Height },
						viewport = new[] { wr.Viewport.ViewportSize.Width, wr.Viewport.ViewportSize.Height },
						source = StartupHook.Hash(sprite),
						before = Save(fixture, actorOrdinal, phase, "before", bytes),
						after = Save(fixture, actorOrdinal, phase, "after", ReadAfter(actual, wr, box)),
					};
					File.AppendAllText(Path.Combine(output, "frames.jsonl"), JsonSerializer.Serialize(record) + "\n");
				});
			}
		}

		phases.Add(phase);
	}

	byte[] ReadAfter(IFinalizedRenderable renderable, WorldRenderer wr, Rectangle box)
	{
		renderable.Render(wr);
		return Read(box);
	}

	byte[] Read(Rectangle box)
	{
		Game.Renderer.Flush();
		var size = box.Size.NextPowerOf2();
		if (!copies.TryGetValue(size, out var sheet))
		{
			sheet = new Sheet(SheetType.BGRA, size);
			sheet.GetData();
			copies.Add(size, sheet);
		}

		var texture = sheet.GetTexture();
		var buffer = Game.Renderer.WorldFrameBufferSize;
		var x = Math.Min(box.X, buffer.Width - size.Width);
		var y = Math.Min(box.Y, buffer.Height - size.Height);
		texture.SetDataFromReadBuffer(new Rectangle(x, y, size.Width, size.Height));
		var pixels = texture.GetData();
		var crop = new byte[4 * box.Width * box.Height];
		for (var row = 0; row < box.Height; row++)
			Array.Copy(pixels, 4 * ((row + box.Y - y) * size.Width + box.X - x), crop, 4 * row * box.Width, 4 * box.Width);
		return crop;
	}

	object Save(Fixture fixture, int ordinal, int phase, string side, byte[] bytes)
	{
		var file = $"{fixture.Actor.Info.Name}-{ordinal}-{band}-{phase}-{side}.bgra";
		File.WriteAllBytes(Path.Combine(output, file), bytes);
		return new { file, sha256 = Convert.ToHexStringLower(SHA256.HashData(bytes)) };
	}

	sealed record DrawProbe(NativeAppearanceProbe Probe, int Phase, int Tick) : IRenderable, IFinalizedRenderable
	{
		public WPos Pos => WPos.Zero;
		public int ZOffset => int.MinValue;
		public bool IsDecoration => true;
		public IRenderable WithZOffset(int newOffset) => this;
		public IRenderable OffsetBy(in WVec offset) => this;
		public IRenderable AsDecoration() => this;
		public IFinalizedRenderable PrepareRender(WorldRenderer wr) => this;
		public Rectangle ScreenBounds(WorldRenderer wr) => Rectangle.Empty;
		public void Render(WorldRenderer wr) { Probe.WrapDraws(wr, Phase, Tick); }
		public void RenderDebugGeometry(WorldRenderer wr) { }
	}

	sealed record CaptureDraw(IFinalizedRenderable Inner, Action Capture) : IFinalizedRenderable
	{
		public Rectangle ScreenBounds(WorldRenderer wr) => Inner.ScreenBounds(wr);
		public void Render(WorldRenderer wr) { Capture(); }
		public void RenderDebugGeometry(WorldRenderer wr) { Inner.RenderDebugGeometry(wr); }
	}
}
