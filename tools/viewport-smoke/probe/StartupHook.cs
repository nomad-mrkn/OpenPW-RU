using System;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Reflection;
using System.Text.Json;
using OpenRA;
using OpenRA.Graphics;
using OpenRA.Mods.Common.Traits;
using OpenRA.Mods.Common.Widgets;
using OpenRA.Traits;
using OpenRA.Widgets;

public static class StartupHook
{
	public static void Initialize()
	{
		var output = Environment.GetEnvironmentVariable("OPW_VIEWPORT_TRACE");
		var shot = Path.ChangeExtension(output, ".capture");
		Game.AfterGameStart += () =>
		{
			var wr = (WorldRenderer)Read(typeof(Game), null, "worldRenderer");
			var world = wr.World;
			if (world.Type != WorldType.Regular)
				return;

			var locale = Environment.GetEnvironmentVariable("OPENPW_UI_LOCALE");
			var introLabel = FluentProvider.GetMessage("button-main-menu-intro");
			var settingsLabel = FluentProvider.GetMessage("button-settings-title");
			var viewport = wr.Viewport;
			var radar = Ui.Root.GetOrNull<RadarWidget>("RADAR");
			var playlist = world.WorldActor.TraitOrDefault<MusicPlaylist>();
			var lastTick = -1;
			var lastCenter = new Vector2(float.NaN, float.NaN);
			viewport.ViewportTick += () =>
			{
				if (File.Exists(shot))
				{
					File.Delete(shot);
					Game.TakeScreenshot();
				}

				var tick = world.WorldTick;
				var center = viewport.CenterLocation;
				if (tick == lastTick && center == lastCenter)
					return;

				lastTick = tick;
				lastCenter = center;
				var cell = world.Map.CellContaining(viewport.CenterPosition);
				var hasRadar = radar != null && (bool)Read(typeof(RadarWidget), radar, "hasRadar");
				var opening = TextNotificationsManager.Notifications.FirstOrDefault(n => n.Pool == TextNotificationPool.Mission);
				File.AppendAllText(output, JsonSerializer.Serialize(new
				{
					pid = Environment.ProcessId,
					locale,
					introLabel,
					settingsLabel,
					utc = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
					tick,
					map = world.Map.Title,
					local = world.LocalPlayer?.PlayerName,
					render = world.RenderPlayer?.PlayerName,
					camera = new[] { center.X, center.Y },
					worldCenter = viewport.CenterPosition.ToString(),
					cell = cell.ToString(),
					explored = world.RenderPlayer?.Shroud.IsExplored(cell),
					visible = world.RenderPlayer?.Shroud.IsVisible(cell),
					view = viewport.ViewportSize.ToString(),
					tl = viewport.TopLeft.ToString(),
					br = viewport.BottomRight.ToString(),
					zoom = viewport.Zoom,
					mouse = Viewport.LastMousePos.ToString(),
					lastMouseMove = Viewport.LastMoveRunTime,
					edgeScroll = Game.Settings.Game.ViewportEdgeScroll,
					inputFocus = Game.Renderer.WindowHasInputFocus,
					music = playlist?.CurrentSong()?.Filename,
					opening = opening is null ? null : new[] { opening.Prefix, opening.Text },
					scissor = wr.Viewport.GetScissorBounds(true).ToString(),
					radar = radar?.RenderBounds.ToString(),
					radarMap = radar == null ? null : Read(typeof(RadarWidget), radar, "mapRect").ToString(),
					radarScale = radar == null ? 0 : (float)Read(typeof(RadarWidget), radar, "previewScale"),
					hasRadar,
					action = world.OrderGenerator.ActionButton.ToString(),
					mode = Game.Settings.Graphics.Mode.ToString(),
					gl = Game.Settings.Graphics.GLProfile.ToString(),
					control = Game.Settings.Game.MouseControlStyle.ToString()
				}) + Environment.NewLine);
			};
		};
	}

	static object Read(Type type, object target, string name) =>
		type.GetField(name, BindingFlags.Static | BindingFlags.Instance | BindingFlags.NonPublic).GetValue(target);
}
