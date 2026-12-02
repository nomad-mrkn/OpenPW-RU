using System;
using System.Globalization;
using System.IO;
using System.Numerics;
using System.Reflection;
using System.Runtime.CompilerServices;
using OpenRA;
using OpenRA.FileFormats;
using OpenRA.Graphics;
using OpenRA.Platforms.Default;
using OpenRA.Primitives;

CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
Platform.OverrideEngineDir(args[0]);
Platform.OverrideSupportDir(Directory.CreateDirectory(Path.Combine(args[1], "support")).FullName);
Platform.OverrideLogDir(Path.Combine(args[1], "logs"));
Log.AddChannel("graphics", "graphics.log");
try
{
	Render(args[1], int.Parse(args[2]), args[3]);
}
finally
{
	Log.Dispose();
}

static void Render(string output, int density, string highResolution)
{
	const int Width = 18, Height = 14;
	Game.InitializeSettings(new Arguments([$"Graphics.HighResolutionWorldRendering={highResolution}"]));
	var settings = Game.Settings.Graphics;
	settings.Mode = WindowMode.Windowed;
	settings.WindowedSize = new int2(320, 240);
	settings.VSync = false;
	using var renderer = new Renderer(new DefaultPlatform(), settings, 1024);
	Game.Renderer = renderer;

	// Screen3DPxPosition only needs the grid dimensions. Supply these without loading a mod or map.
	var world = (WorldRenderer)RuntimeHelpers.GetUninitializedObject(typeof(WorldRenderer));
	typeof(WorldRenderer).GetField(nameof(WorldRenderer.TileSize))!.SetValue(world, new Size(32, 32));
	typeof(WorldRenderer).GetField(nameof(WorldRenderer.TileScale))!.SetValue(world, 1024);

	var fixtureSize = new Size(Width * density, Height * density);
	var fixturePath = Path.Combine(output, "fixture.png");
	var pixels = new byte[4 * fixtureSize.Width * fixtureSize.Height];
	for (var y = 0; y < fixtureSize.Height; y++)
	{
		for (var x = 0; x < fixtureSize.Width; x++)
		{
			var lx = x / density;
			var ly = y / density;
			if ((lx < 2 && ly < 2) || (lx >= Width - 3 && ly >= Height - 2))
				continue;

			var i = 4 * (y * fixtureSize.Width + x);
			var stripe = lx >= 3 && lx < 15 && ly >= 7 && ly < 11;
			var anchor = lx >= 4 && lx < 6 && ly >= 3 && ly < 5;
			var shade = stripe ? (density == 1 ? 128 : x % 2 == 0 ? 48 : 208) : 164;
			pixels[i] = anchor ? (byte)255 : (byte)shade;
			pixels[i + 1] = anchor ? (byte)255 : (byte)shade;
			pixels[i + 2] = anchor ? (byte)0 : (byte)shade;
			pixels[i + 3] = 255;
		}
	}

	new Png(pixels, SpriteFrameType.Bgra32, fixtureSize.Width, fixtureSize.Height).Save(fixturePath);
	using var fixture = File.OpenRead(fixturePath);
	using var atlas = new SheetBuilder(SheetType.BGRA, 64);
	var frameSprite = atlas.Add(new Png(fixture));
	var sprite = new Sprite(frameSprite.Sheet, frameSprite.Bounds, 0, new Vector3(3, -2, 0), frameSprite.Channel, scale: 1f / density);
	var renderable = new SpriteRenderable(sprite, new WPos(247 * 32, 174 * 32, 3 * 32), new WVec(2 * 32, -32, 0),
		0, null, 1, 1, Vector3.One, TintModifiers.None, false);

	var camera = new Vector2(240, 180);
	var viewport = new Size(160, 120);
	renderer.SetMaximumViewportSize(new Size(320, 240));
	renderer.BeginWorld(camera, viewport);
	// Nested world scissors also exercise restoration of the parent in logical coordinates.
	renderer.EnableScissor(new Rectangle(int2.Zero, viewport));
	renderer.EnableScissor(new Rectangle(0, 0, 1, 1));
	renderer.DisableScissor();
	renderable.PrepareRender(world).Render(world);
	renderer.DisableScissor();
	renderer.BeginUI();
	renderer.EndFrame(new NoInput());
	var framePath = Path.Combine(output, "frame.png");
	renderer.SaveScreenshot(framePath);
	// SaveScreenshot queues the PNG write on the thread pool. Wait for the closed file.
	for (var attempt = 0; attempt < 250; attempt++)
	{
		try
		{
			using var frame = File.Open(framePath, FileMode.Open, FileAccess.Read, FileShare.None);
			Console.WriteLine($"profile={renderer.GLProfile}{Environment.NewLine}GL={renderer.GLVersion}");
			Console.WriteLine($"surface={renderer.NativeResolution} viewport={viewport} center={camera} zoom=2 worldBuffer={renderer.WorldFrameBufferSize}");
			Console.WriteLine($"source={fixtureSize} logicalSize={sprite.Size} offset={sprite.Offset} worldSprite={renderable.ScreenBounds(world)}");
			return;
		}
		catch (IOException)
		{
			System.Threading.Thread.Sleep(20);
		}
	}

	throw new IOException("Timed out waiting for the engine screenshot.");
}

sealed class NoInput : IInputHandler
{
	public void ModifierKeys(Modifiers mods) { }
	public void OnKeyInput(KeyInput input) { }
	public void OnMouseInput(MouseInput input) { }
	public void OnTextInput(string text) { }
}
