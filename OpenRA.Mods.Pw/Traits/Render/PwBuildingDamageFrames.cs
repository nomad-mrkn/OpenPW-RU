#region Copyright & License Information
/*
 * Copyright (c) The OpenPW Developers and Contributors
 * This file is part of OpenPW, which is free software. It is made
 * available to you under the terms of the GNU General Public License
 * as published by the Free Software Foundation, either version 3 of
 * the License, or (at your option) any later version. For more
 * information, see COPYING.
 */
#endregion
using System;
using System.IO;
using System.Linq;
using System.Numerics;
using OpenRA.Graphics;
using OpenRA.Mods.Pw.AssetInstaller;
using OpenRA.Primitives;
using OpenRA.Traits;

namespace OpenRA.Mods.Pw.Traits.Render
{
	[TraitLocation(SystemActors.World | SystemActors.EditorWorld)]
	[Desc("Loads the original building damage banks into memory from a local Primitive Wars installation.")]
	public class PwBuildingDamageFramesInfo : TraitInfo
	{
		public override object Create(ActorInitializer init) { return new PwBuildingDamageFrames(); }
	}

	public sealed class PwBuildingDamageFrames : IWorldLoaded, INotifyActorDisposing
	{
		internal const int Phases = 21;
		const int BandCount = 3;
		const int FamilyCount = 9;
		const int FramesPerFamily = Phases * BandCount;
		const string ArchiveName = "Jw2_07.trc";

		internal sealed record Frame(Sprite Sprite, int2 Offset);
		Frame[] frames;
		PwDamageBlitter blitter;
		internal PwDamageBlitter Blitter => blitter ??= new PwDamageBlitter(Game.Renderer);
		SheetBuilder sheets;

		internal bool Available => frames != null;
		internal Frame GetFrame(int family, int band, int phase) => frames[family * FramesPerFamily + (band - 1) * Phases + phase];

		void IWorldLoaded.WorldLoaded(World world, WorldRenderer wr)
		{
			try
			{
				var source = FindSource();
				if (source == null)
				{
					Log.Write("debug", $"Building damage animations require the local {ArchiveName} archive.");
					return;
				}

				var archive = new TrcArchive(source);
				sheets = new SheetBuilder(SheetType.BGRA, 2048);
				var loaded = new Frame[FamilyCount * FramesPerFamily];
				for (var family = 0; family < FamilyCount; family++)
				{
					var paletteMember = 40 + family * (FramesPerFamily + 1);
					var palette = archive.Read(paletteMember);
					if (palette.Length != 1024)
						throw new InvalidDataException($"Invalid building damage palette at member {paletteMember}.");

					for (var i = 0; i < FramesPerFamily; i++)
					{
						var offset = 0;
						var frame = ChrFile.ReadFrame(archive.Read(paletteMember + 1 + i), ref offset);
						loaded[family * FramesPerFamily + i] = Pack(frame, palette);
					}
				}

				frames = loaded;
			}
			catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException)
			{
				sheets?.Dispose();
				sheets = null;
				Log.Write("debug", $"Building damage animations could not be loaded: {e.Message}");
			}
		}

		static string FindSource()
		{
			const string ManifestPrefix = ", converted from ";
			var manifest = Path.Combine(PwContent.Folder, PwContent.ManifestFile);
			var header = File.Exists(manifest) ? File.ReadLines(manifest).FirstOrDefault() : null;
			var start = header?.IndexOf(ManifestPrefix, StringComparison.Ordinal) ?? -1;
			var installed = start >= 0 ? header[(start + ManifestPrefix.Length)..] : null;
			foreach (var path in new[] { Environment.GetEnvironmentVariable("GAME_SRC_DIR"), installed })
				if (!string.IsNullOrWhiteSpace(path) && File.Exists(Path.Combine(path, ArchiveName)))
					return Path.Combine(path, ArchiveName);

			var detected = PwContent.Detect();
			return detected == null ? null : Path.Combine(detected, ArchiveName);
		}

		Frame Pack(ChrFile.Frame frame, byte[] palette)
		{
			var pixels = new byte[4 * frame.Pixels.Length];
			for (var i = 0; i < frame.Pixels.Length; i++)
			{
				var index = frame.Pixels[i];
				if (index == 0)
					continue;

				pixels[4 * i] = palette[4 * index + 2];
				pixels[4 * i + 1] = palette[4 * index + 1];
				pixels[4 * i + 2] = palette[4 * index];
				pixels[4 * i + 3] = byte.MaxValue;
			}

			var sprite = sheets.Add(pixels, SpriteFrameType.Bgra32, new Size(frame.Width, frame.Height), 0, Vector3.Zero);
			return new Frame(sprite, new int2(frame.OffsetX, frame.OffsetY));
		}

		void INotifyActorDisposing.Disposing(Actor self)
		{
			blitter?.Dispose();
			sheets?.Dispose();
		}
	}
}
