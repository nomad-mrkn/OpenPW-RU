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
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Runtime.CompilerServices;
using OpenRA.Graphics;
using OpenRA.Mods.Common.Graphics;
using OpenRA.Primitives;
using OpenRA.Traits;
using static OpenRA.Mods.Pw.Traits.PwTeamColors;

namespace OpenRA.Mods.Pw.Traits.Render
{
	public sealed class PwTeamSpriteSequenceLoader : DefaultSpriteSequenceLoader
	{
		internal static readonly ConditionalWeakTable<Sprite, Dictionary<uint, Sprite>> Variants = new();
		Profile profile;

		public override ISpriteSequence CreateSequence(ModData modData, string tileset, SpriteCache cache,
			string image, string sequence, MiniYaml data, MiniYaml defaults)
		{
			profile ??= Profile.Load(modData.DefaultFileSystem);
			return profile.Campaign.Count == 0 ? base.CreateSequence(modData, tileset, cache, image, sequence, data, defaults)
				: new TeamSequence(cache, this, image, sequence, data, defaults, profile);
		}

		sealed class TeamSequence(SpriteCache cache, ISpriteSequenceLoader loader, string image, string sequence,
			MiniYaml data, MiniYaml defaults, Profile profile, string variant = null)
			: DefaultSpriteSequence(cache, loader, image, sequence, data, defaults)
		{
			Dictionary<uint, TeamSequence> alternates;

			public override void ReserveSprites(ModData modData, string tileset, SpriteCache spriteCache, MiniYaml sequenceData, MiniYaml sequenceDefaults)
			{
				base.ReserveSprites(modData, tileset, spriteCache, sequenceData, sequenceDefaults);
				var filename = LoadField(Filename, sequenceData, sequenceDefaults);
				var path = filename != null && filename.StartsWith("content|", StringComparison.Ordinal) ? filename[8..] : filename;
				if (variant != null || path == null || !path.StartsWith("units/", StringComparison.Ordinal) ||
					sequenceData.NodeWithKeyOrDefault(Combine.Key) != null)
					return;

				foreach (var (owner, ramp) in profile.Campaign)
				{
					var alternatePath = "content|" + Profile.VariantPath(path, ramp);
					if (!modData.DefaultFileSystem.Exists(alternatePath))
						continue;

					var alternate = new TeamSequence(spriteCache, Loader, image, Name, sequenceData, sequenceDefaults, profile, alternatePath);
					alternate.ReserveSprites(modData, tileset, spriteCache, sequenceData, sequenceDefaults);
					(alternates ??= []).Add(Convert.ToUInt32(owner, 16), alternate);
				}
			}

			protected override IEnumerable<ReservationInfo> ParseFilenames(ModData modData, string tileset,
				ImmutableArray<int> frames, MiniYaml sequenceData, MiniYaml sequenceDefaults)
			{
				foreach (var file in base.ParseFilenames(modData, tileset, frames, sequenceData, sequenceDefaults))
					yield return variant == null ? file : new ReservationInfo(variant, file.LoadFrames, file.Frames, file.Location);
			}

			public override void ResolveSprites(SpriteCache spriteCache)
			{
				base.ResolveSprites(spriteCache);
				if (alternates == null)
					return;

				foreach (var (owner, alternate) in alternates)
				{
					alternate.ResolveSprites(spriteCache);
					for (var i = 0; i < sprites.Length; i++)
						if (sprites[i] != null)
							Variants.GetOrCreateValue(sprites[i]).Add(owner, alternate.sprites[i]);
				}

				alternates = null;
			}
		}
	}

	public sealed class PwTeamColorSpritesInfo : TraitInfo
	{
		public override object Create(ActorInitializer init) => new PwTeamColorSprites(init.Self.World.Map.Categories.Contains("Campaign"));
	}

	sealed class PwTeamColorSprites(bool campaign) : IRenderModifier
	{
		// SpriteRenderable exposes its draw state except for the sprite, scale and rotation.
		[UnsafeAccessor(UnsafeAccessorKind.Field, Name = "sprite")]
		internal static extern ref Sprite GetSprite(SpriteRenderable renderable);
		[UnsafeAccessor(UnsafeAccessorKind.Field, Name = "scale")]
		static extern ref float GetScale(SpriteRenderable renderable);
		[UnsafeAccessor(UnsafeAccessorKind.Field, Name = "rotation")]
		static extern ref WAngle GetRotation(SpriteRenderable renderable);

		IEnumerable<IRenderable> IRenderModifier.ModifyRender(Actor self, WorldRenderer wr, IEnumerable<IRenderable> renderables)
		{
			if (!campaign)
				return renderables;

			var owner = self.EffectiveOwner is { Disguised: true } disguise ? disguise.Owner : self.Owner;
			return owner.NonCombatant || owner.Color != Player.GetColor(owner) ? renderables :
				Bind(renderables, "player" + owner.InternalName, owner.PlayerReference.Color.ToArgb());
		}

		IEnumerable<Rectangle> IRenderModifier.ModifyScreenBounds(Actor self, WorldRenderer wr, IEnumerable<Rectangle> bounds) => bounds;

		internal static IEnumerable<IRenderable> Bind(IEnumerable<IRenderable> renderables, string palette, uint owner)
		{
			foreach (var renderable in renderables)
			{
				if (renderable is SpriteRenderable sprite && sprite.Palette?.Name == palette &&
					GetSprite(sprite) is { } original && PwTeamSpriteSequenceLoader.Variants.TryGetValue(original, out var variants) &&
					variants.TryGetValue(owner, out var variant) && variant.TextureScale == original.TextureScale)
				{
					// The variant already has the owner's exact RGB. Keep the engine's placement, tint and blending.
					yield return new SpriteRenderable(variant, sprite.Pos - sprite.Offset, sprite.Offset, sprite.ZOffset,
						null, GetScale(sprite), sprite.Alpha, sprite.Tint, sprite.TintModifiers, sprite.IsDecoration, GetRotation(sprite));
				}
				else
					yield return renderable;
			}
		}
	}
}
