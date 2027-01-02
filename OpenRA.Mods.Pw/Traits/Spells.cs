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
using System.Linq;
using OpenRA.Mods.Common;
using OpenRA.Mods.Common.Effects;
using OpenRA.Mods.Common.Traits;
using OpenRA.Mods.Pw.Activities;
using OpenRA.Mods.Pw.Effects;
using OpenRA.Primitives;
using OpenRA.Support;
using OpenRA.Traits;

namespace OpenRA.Mods.Pw.Traits
{
	public enum PwSpellTarget { Unit, Ground, Self }

	[Desc("A spell (JW2_11 records, docs/game/rules.md): cast from the command panel (order PwSpell, TargetString = Name) ",
		"on a unit, a place or the caster itself, once the caster has MinLevel and its owner Prerequisites (record ",
		"0x160, 0x15c). It costs Cost kill points (Demon: health, PwKillPoints; the caster needs more than that) and ",
		"ManaCost mana (PwMana). Its effect grows with the caster's spell power (PwLevels.SpellPower). What it does, in ",
		"any mix: Damage (or Heal) every StepInterval ticks for Steps steps, to the target unit or, with a Radius, to ",
		"the units around the target (at a random point within Scatter of it each step); Shield; PetrifyTicks of ",
		"stone; Teleport the caster; a jump portal (PortalTicks); an Illusion of the target unit; Resurrect the dead; ",
		"Summon units; KillsCaster.")]
	public class PwSpellInfo : PausableConditionalTraitInfo, Requires<IHealthInfo>
	{
		[FieldLoader.Require]
		[Desc("Identifies the spell in its order; also the fluent label spell-<Name> and tooltip spell-<Name>-desc.")]
		public readonly string Name = null;

		public readonly PwSpellTarget Target = PwSpellTarget.Ground;

		[Desc("Target movement classes it can hit (record 0x154): 1 ground, 2 buildings/structures, 4 hovering units, 8 air.")]
		public readonly int TargetMask = 31;

		[Desc("Stock spell button hotkey (record 0x158 ASCII, e.g. R for Rise death).")]
		public readonly string Hotkey = null;

		[Desc("Whose units it can be aimed at (Target: Unit).")]
		public readonly PlayerRelationship TargetRelationships = PlayerRelationship.Enemy | PlayerRelationship.Neutral;

		[Desc("Whose units its area effects reach.")]
		public readonly PlayerRelationship AffectsRelationships = PlayerRelationship.Enemy | PlayerRelationship.Neutral;

		[Desc("The caster casts it on its own every AutoHealInterval ticks, whatever it is doing, while it has more mana ",
			"than ManaPerStep (Cure, as Pw.exe 0x457730): on the unit it was last ordered to cast on while that is hurt ",
			"and in Range, otherwise on the hurt eligible ally with the lowest CurePriority, then lowest ActorID. Each cast heals for its Steps.")]
		public readonly bool AutoHeal = false;

		[Desc("Ticks between AutoHeal casts (the original's every 16 ticks, staggered between units).")]
		public readonly int AutoHealInterval = PwTime.Ticks(16);

		[Desc("AutoHeal starts on. The player turns it off and on with a right click on the spell's button (order ",
			"PwSpellAutoCast); off, the spell is only cast when ordered.")]
		public readonly bool AutoCastByDefault = true;

		[Desc("Kill points spent (spell record 0x1e0).")]
		public readonly int Cost = 0;

		[Desc("Mana spent (record 0x1e4).")]
		public readonly int ManaCost = 0;

		[Desc("Mana spent on each step (Cure: it goes on while the mana lasts).")]
		public readonly int ManaPerStep = 0;

		[Desc("Lowest caster level that can cast it (record 0x160).")]
		public readonly int MinLevel = 0;

		[Desc("Research its owner needs (record 0x15c).")]
		public readonly string[] Prerequisites = Array.Empty<string>();

		public readonly WDist Range = WDist.FromCells(6);

		[Desc("Damage per step (record 0x1e8, raised by spell power).")]
		public readonly int Damage = 0;

		[Desc("Health given back per step (record 0x1e8 when positive, raised by spell power).")]
		public readonly int Heal = 0;

		[Desc("Steps (1 = one blow).")]
		public readonly int Steps = 1;

		[Desc("Ticks between steps. Spell art advances one frame per tick, so a blow on every frame is 1 (record 0x8bc ",
			"lists the frames that hit); a jump portal throws every 4.")]
		public readonly int StepInterval = PwTime.Ticks(1);

		[Desc("Ticks before the first step: the effect frame that hits (record 0x8bc), one frame per tick.")]
		public readonly int Delay = 0;

		[Desc("Exclusive random delay bound in world ticks, sampled in whole original ticks.")]
		public readonly int RandomDelay = 0;

		[Desc("The effect art is played again each time it ends until this many ticks have passed (Noxious gas: its ",
			"cloud loops for its duration, record 0x1f4). 0: once.")]
		public readonly int EffectTicks = 0;

		[Desc("Radius of the area (record 0x1f8). Zero: the target unit only.")]
		public readonly WDist Radius = WDist.Zero;

		[Desc("Each step lands at a random point this far from the target (Meteor).")]
		public readonly WDist Scatter = WDist.Zero;

		[Desc("Reach only living units (PwLivingInfo), not machines or buildings.")]
		public readonly bool LivingOnly = false;

		[Desc("Damage a shield (PwShield) soaks up for each unit it reaches (raised by spell power).")]
		public readonly int Shield = 0;

		[Desc("Ticks the shield lasts; 0 until used up.")]
		public readonly int ShieldTicks = 0;

		[Desc("Ticks the target unit is turned to stone (raised by spell power): it can't move or attack.")]
		public readonly int PetrifyTicks = 0;

		[Desc("Condition the target's ExternalCondition grants while it is stone.")]
		public readonly string PetrifyCondition = "petrified";

		[Desc("The caster moves to the target place at once.")]
		public readonly bool Teleport = false;

		[Desc("Ticks a jump portal stays open at the target place (raised by spell power): enemy units that come within ",
			"Radius are thrown PortalThrow away.")]
		public readonly int PortalTicks = 0;

		public readonly WDist PortalThrow = WDist.FromCells(12);

		[Desc("A copy of the target unit appears beside it, its owner the caster's. It is granted IllusionCondition, with ",
			"which the rules take its firepower away and make it vanish after a while (^Unit).")]
		public readonly bool Illusion = false;

		[Desc("Condition the copy's ExternalCondition grants.")]
		public readonly string IllusionCondition = "illusion";

		[Desc("The body (PwBody) at the target place, within Radius, that the caster's owner sees comes back, the ",
			"caster's own whoever owned it, with ResurrectHealth and ResurrectMana percent of its most (Pw.exe ",
			"0x479397: record 10's 0x1e8 and 0x1ec). With no body there, it isn't cast.")]
		public readonly bool Resurrect = false;

		public readonly int ResurrectHealth = 50;

		public readonly int ResurrectMana = 50;

		[ActorReference]
		[Desc("Unit types drawn independently at the target point.")]
		public readonly string[] Summon = Array.Empty<string>();

		public readonly int SummonCount = 0;

		[Desc("The caster dies casting it (Suicide, Meteor).")]
		public readonly bool KillsCaster = false;

		[Desc("Image of the effect (sequence EffectSequence).")]
		public readonly string Image = null;

		[Desc("Image whose icon sequence is the button.")]
		public readonly string Icon = null;

		public readonly string EffectSequence = "effect";

		[Desc("Optional animation attached to the caster when the spell starts.")]
		[SequenceReference(nameof(Image), allowNullImage: true)]
		public readonly string CastSequence = null;

		public readonly string EffectPalette = "effect";

		public readonly string Sound = null;

		[Desc("Volume of Sound, 1 = as recorded.")]
		public readonly float SoundVolume = 1f;

		[Desc("Sound is not started again while the caster's last one is still playing (AutoHeal casts come faster ",
			"than Cure's sound lasts).")]
		public readonly bool SoundOnce = false;

		[VoiceReference]
		public readonly string Voice = "Action";

		public override object Create(ActorInitializer init) { return new PwSpell(this); }
	}

	public class PwSpell : PausableConditionalTrait<PwSpellInfo>, IResolveOrder, IOrderVoice, ITick, ISync
	{
		// RU 0x478eea..0x478f3c draws whole ticks and pixels with exclusive upper bounds.
		internal static int RollDelay(MersenneTwister random, int bound) =>
			PwTime.Ticks(random.Next(bound / PwTime.TicksPerOriginal));

		internal static int RollOffset(MersenneTwister random, int extent)
		{
			const int UnitsPerPixel = PwSplashGeometry.Pixel;
			var pixels = extent / UnitsPerPixel;
			return random.Next(-pixels, pixels) * UnitsPerPixel;
		}

		// RU 0x478eea..0x478f67: a rejected axis consumes the attempt and skips any remaining draws.
		internal static WPos? RollStep(MersenneTwister random, Rectangle bounds, WPos target, int randomDelay, int scatter, out int delay)
		{
			delay = randomDelay > 0 ? RollDelay(random, randomDelay) : 0;
			if (scatter == 0)
				return target;

			var x = target.X + RollOffset(random, scatter);
			if (x < bounds.Left * 1024 || x >= bounds.Right * 1024)
				return null;

			var y = target.Y + RollOffset(random, scatter);
			if (y < bounds.Top * 1024 || y >= bounds.Bottom * 1024)
				return null;

			return new WPos(x, y, target.Z);
		}

		public const string OrderID = "PwSpell";
		public const string AutoCastOrderID = "PwSpellAutoCast";

		// AutoHeal: the unit the player last cast it on, healed first; phase in the world clock.
		Actor preferred;
		int autoHealPhase = -1;
		ISound sound;

		// AutoHeal on (the button glows): the caster casts on its own. Off: only when ordered.
		[VerifySync]
		public bool AutoCast { get; private set; }

		public PwSpell(PwSpellInfo info)
			: base(info)
		{
			AutoCast = info.AutoCastByDefault;
		}

		public static Order SetAutoCast(Actor self, string name, bool on) =>
			new(AutoCastOrderID, self, false) { TargetString = name, ExtraData = on ? 1u : 0u };

		public static Order Cast(Actor self, string name, Target target) =>
			new(OrderID, self, target, false) { TargetString = name };

		public bool IsUnlocked(Actor self) => !self.Disposed
			&& (self.TraitOrDefault<PwLevels>()?.Level ?? 0) >= Info.MinLevel
			&& (Info.Prerequisites.Length == 0 || self.Owner.PlayerActor.Trait<TechTree>().HasPrerequisites(Info.Prerequisites));

		// Kill points must stay above zero; mana must cover the cost.
		// Paused (PauseOnCondition: turned to stone, …) it can't be cast at all.
		public bool IsReady(Actor self) => IsUnlocked(self) && !IsTraitDisabled && !IsTraitPaused && self.Trait<IHealth>().HP > Info.Cost
			&& (Info.ManaCost + Info.ManaPerStep == 0 || (self.TraitOrDefault<PwMana>()?.Mana ?? 0) >= Math.Max(Info.ManaCost, Info.ManaPerStep));

		public bool TargetAllowed(Actor target)
		{
			var types = target.GetEnabledTargetTypes();
			if (types.Contains("Structure"))
				return (Info.TargetMask & 2) != 0;
			if (types.Contains("Air"))
				return (Info.TargetMask & 8) != 0;
			if (types.Contains("Hover"))
				return (Info.TargetMask & 4) != 0;
			return (Info.TargetMask & 1) != 0;
		}

		public bool CanTarget(Actor self, Actor target) =>
			target != null && !target.IsDead && target.IsInWorld && target.Info.HasTraitInfo<IHealthInfo>()
			&& TargetAllowed(target) && Info.TargetRelationships.HasRelationship(self.Owner.RelationshipWith(target.Owner));

		static int Power(Actor self, int value) => value + value * (self.TraitOrDefault<PwLevels>()?.SpellPower ?? 0) / 100;

		void IResolveOrder.ResolveOrder(Actor self, Order order)
		{
			if (order.OrderString == AutoCastOrderID && order.TargetString == Info.Name && Info.AutoHeal)
			{
				AutoCast = order.ExtraData != 0;
				return;
			}

			if (order.OrderString != OrderID || order.TargetString != Info.Name || !IsReady(self))
				return;

			var target = Info.Target == PwSpellTarget.Self ? Target.FromActor(self) : order.Target;
			if (Info.Target == PwSpellTarget.Unit && (target.Type != TargetType.Actor || !CanTarget(self, target.Actor)))
				return;

			if (Info.Target == PwSpellTarget.Ground && target.Type == TargetType.Invalid)
				return;

			if (Info.Resurrect && FindBody(self, target.CenterPosition) == null)
				return;

			self.QueueActivity(order.Queued, new CastSpell(self, this, target));
		}

		string IOrderVoice.VoicePhraseForOrder(Actor self, Order order) =>
			order.OrderString == OrderID && order.TargetString == Info.Name ? Info.Voice : null;

		// AutoHeal, as Pw.exe's passive routine (0x457730): every AutoHealInterval ticks, staggered between units by
		// their number, a caster with more mana than one step costs casts on one hurt ally in Range (not itself). Each
		// cast then heals its target for Steps ticks (0x478649), one at a time: the next cast comes as the last ends.
		// After an explicit order, resume the original per-type priority (0x677408) and first-unit tie break.
		void ITick.Tick(Actor self)
		{
			if (!Info.AutoHeal || !AutoCast)
				return;

			var interval = Math.Max(1, Info.AutoHealInterval);
			if (autoHealPhase < 0)
			{
				// The stock slot counts units, excluding the world, players and buildings.
				// Keep its phase across later deaths and changes to the autocast toggle.
				var slot = self.World.Actors.Count(a => a.ActorID < self.ActorID && a.Info.HasTraitInfo<IHealthInfo>()
					&& (a.Info.HasTraitInfo<MobileInfo>() || a.Info.HasTraitInfo<AircraftInfo>()));
				var entered = (self.World.WorldTick - 1) / PwTime.TicksPerOriginal;
				autoHealPhase = PwTime.Ticks(entered + slot) % interval;
			}

			if (self.World.WorldTick % interval != autoHealPhase)
				return;

			if (self.IsDead || !self.IsInWorld || !IsReady(self) || (self.TraitOrDefault<PwMana>()?.Mana ?? 0) <= Info.ManaPerStep)
				return;

			// 0x45788b uses the original pixel distance, which can include points beyond the circle.
			var origin = self.CenterPosition;
			var range = Info.Range.Length / PwSplashGeometry.Pixel;
			bool Hurt(Actor a) => a != self && CanTarget(self, a) && a.Info.HasTraitInfo<PwLivingInfo>()
				&& PwHunter.OriginalDistance(a.CenterPosition - origin) <= range
				&& a.TraitOrDefault<IHealth>() is IHealth health
				&& health.HP < health.MaxHP;
			if (preferred != null && !Hurt(preferred))
				preferred = null;

			var reach = (range + 1) * PwSplashGeometry.Pixel - 1;
			var box = new WVec(reach, reach, 0);
			var target = preferred ?? self.World.ActorMap.ActorsInBox(origin - box, origin + box)
				.Where(Hurt)
				.OrderBy(a => a.Info.TraitInfo<PwLivingInfo>().CurePriority)
				.ThenBy(a => a.ActorID)
				.FirstOrDefault();

			if (target != null)
				Cast(self, Target.FromActor(target), ordered: false);
		}

		// Called by CastSpell once the caster is in range, facing the target.
		public void Release(Actor self, Target target) => Cast(self, target, ordered: true);

		// Resurrect's body at the place, the one the caster's owner sees there: the dead unit's .chr 0x360
		// collision rectangle containing the click (Pw.exe 0x475104).
		public PwGraveyard.Grave FindBody(Actor self, WPos pos) =>
			self.World.WorldActor.TraitOrDefault<PwGraveyard>()?.Find(self.World, self.Owner, pos);

		void Cast(Actor self, Target target, bool ordered)
		{
			if (!IsReady(self))
				return;

			// The body may have gone while the caster came: then nothing is spent.
			var body = Info.Resurrect ? FindBody(self, target.CenterPosition) : null;
			if (Info.Resurrect && body == null)
				return;

			if (Info.Cost > 0)
				self.Trait<IHealth>().InflictDamage(self, self, new Damage(Info.Cost), true);

			if (Info.ManaCost > 0)
				self.Trait<PwMana>().Spend(Info.ManaCost);

			var pos = target.CenterPosition;
			var victim = Info.Target == PwSpellTarget.Unit ? target.Actor : null;
			if (ordered && Info.AutoHeal && victim != null)
				preferred = victim;

			var world = self.World;

			// A cast on its own is heard only where the viewer sees the caster (it mustn't give away a Unicorn in the
			// fog).
			var viewer = world.RenderPlayer;
			var heard = ordered || viewer == null || self.CanBeViewedByPlayer(viewer);
			if (Info.Sound != null && heard && (!Info.SoundOnce || sound == null || sound.Complete))
				sound = Game.Sound.Play(SoundType.World, Info.Sound, pos, Info.SoundVolume);

			if (Info.Image != null)
			{
				if (Info.CastSequence != null)
					world.AddFrameEndTask(w => w.Add(new PwSpriteEffect(w, Info.Image, Info.CastSequence, self.CenterPosition, self, maximum: true, casting: true)));

				if (Info.PortalTicks == 0)
				{
					ShowEffect(world, victim, pos);

					// Looped for EffectTicks: again each time the art ends.
					var sequence = world.Map.Sequences.GetSequence(Info.Image, Info.EffectSequence);
					var length = Math.Max(1, sequence.Length * sequence.Tick / 40);
					for (var t = length; t < Info.EffectTicks; t += length)
					{
						var delay = t;
						world.AddFrameEndTask(w => w.Add(new OpenRA.Effects.DelayedAction(delay, () => ShowEffect(w, victim, pos))));
					}
				}
			}

			if (victim != null && Info.PetrifyTicks > 0)
			{
				var ticks = Power(self, Info.PetrifyTicks);
				void Petrify()
				{
					if (victim.IsDead || !victim.IsInWorld)
						return;

					var stone = victim.TraitsImplementing<ExternalCondition>()
						.FirstOrDefault(c => c.Info.Condition == Info.PetrifyCondition && c.CanGrantCondition(self));
					// ExternalCondition keeps the expiry tick active too; subtract one for the exact duration.
					stone?.GrantCondition(victim, self, Math.Max(1, ticks - 1));
				}

				// The petrified flag and stone counter start on the effect's hit frame (record 0x8bc).
				if (Info.Delay == 0)
					Petrify();
				else
					world.AddFrameEndTask(w => w.Add(new OpenRA.Effects.DelayedAction(Info.Delay, Petrify)));
			}

			if (Info.Shield > 0)
				foreach (var a in Reached(self, victim, pos))
					a.TraitOrDefault<PwShield>()?.Grant(Power(self, Info.Shield), Info.ShieldTicks);

			if (Info.Damage != 0 || Info.Heal != 0)
			{
				var damage = Power(self, Info.Damage);
				var heal = Power(self, Info.Heal);
				var exhausted = false;
				void ApplyStep(WPos impact)
				{
					// A depleted Cure ends. Later regeneration funds the next cast,
					// never a previously queued step of this cast.
					if (!exhausted)
						exhausted = !Step(self, victim, impact, damage, heal);
				}

				for (var step = 0; step < Info.Steps; step++)
				{
					// A blow without delay lands at once.
					var impact = RollStep(world.SharedRandom, world.Map.Bounds, pos, Info.RandomDelay, Info.Scatter.Length, out var jitter);
					if (!impact.HasValue)
						continue;

					var delay = Info.Delay + step * Info.StepInterval + jitter;
					if (Info.AutoHeal)
						delay += PwTime.TicksPerOriginal;

					if (delay == 0)
						ApplyStep(impact.Value);
					else
						world.AddFrameEndTask(w => w.Add(new OpenRA.Effects.DelayedAction(delay, () => ApplyStep(impact.Value))));
				}
			}

			if (Info.Teleport)
				world.AddFrameEndTask(w => TeleportCaster(self, pos));

			if (Info.PortalTicks > 0)
				OpenPortal(self, pos, Power(self, Info.PortalTicks));

			if (Info.Illusion && victim != null)
				world.AddFrameEndTask(w => MakeIllusion(self, victim, w));

			if (body != null)
			{
				world.WorldActor.Trait<PwGraveyard>().Take(body);
				world.AddFrameEndTask(w => RaiseDead(self, body, w));
			}

			if (Info.SummonCount > 0 && Info.Summon.Length > 0)
				world.AddFrameEndTask(w => Raise(self, w, w.Map.CellContaining(pos)));

			if (Info.KillsCaster)
			{
				// Suicide kills on its hit frame (0x478741..0x478757). Meteor consumes the caster immediately.
				void KillCaster()
				{
					if (!self.IsDead)
						self.Kill(self);
				}

				if (Info.Target == PwSpellTarget.Self && Info.Delay > 0)
					world.AddFrameEndTask(w => w.Add(new OpenRA.Effects.DelayedAction(Info.Delay, KillCaster)));
				else
					world.AddFrameEndTask(w => KillCaster());
			}
		}

		void ShowEffect(World world, Actor victim, WPos pos)
		{
			var image = Info.Image;
			// Cure uses mode 3 at the caster and mode 2 at the recipient.
			if (Info.CastSequence != null)
			{
				world.AddFrameEndTask(w => w.Add(new PwSpriteEffect(w, image, Info.EffectSequence, pos, victim, maximum: true)));
				return;
			}

			world.AddFrameEndTask(w => w.Add(victim != null
				? new SpriteEffect(victim, w, image, Info.EffectSequence, Info.EffectPalette)
				: new SpriteEffect(pos, w, image, Info.EffectSequence, Info.EffectPalette)));
		}

		// The units an effect reaches: the target unit, or those within the radius of the place.
		IEnumerable<Actor> Reached(Actor self, Actor victim, WPos pos)
		{
			if (Info.Radius == WDist.Zero)
				return victim != null && !victim.IsDead && victim.IsInWorld ? new[] { victim } : Enumerable.Empty<Actor>();

			return self.World.FindActorsInCircle(pos, Info.Radius)
				.Where(a => !a.IsDead && a.IsInWorld && a.TraitOrDefault<IHealth>() != null
					&& (!Info.LivingOnly || a.Info.HasTraitInfo<PwLivingInfo>())
					&& TargetAllowed(a)
					&& Info.AffectsRelationships.HasRelationship(self.Owner.RelationshipWith(a.Owner)))
				.ToList();
		}

		bool Step(Actor self, Actor victim, WPos pos, int damage, int heal)
		{
			// Cure goes on while the caster lives and has the mana, and spends it only on a unit that is still hurt
			// (Pw.exe 0x478649).
			if (Info.ManaPerStep > 0)
			{
				if (self.IsDead || (heal > 0 && damage == 0 && !Reached(self, victim, pos).Any(a => a.Trait<IHealth>().HP < a.Trait<IHealth>().MaxHP)))
					return false;

				if (self.TraitOrDefault<PwMana>()?.Spend(Info.ManaPerStep) != true)
					return false;
			}

			if (Info.Scatter > WDist.Zero && Info.Image != null)
				ShowEffect(self.World, null, pos);

			foreach (var a in Reached(self, victim, pos))
			{
				// A caster that is gone (killed meanwhile) can't take the credit.
				var by = self.Disposed ? a : self;
				if (damage > 0)
					a.InflictDamage(by, new Damage(damage));

				var health = a.Trait<IHealth>();
				if (heal > 0 && health.HP < health.MaxHP)
					health.InflictDamage(a, by, new Damage(-Math.Min(heal, health.MaxHP - health.HP)), true);
			}

			return true;
		}

		static void TeleportCaster(Actor self, WPos pos)
		{
			if (self.IsDead || !self.IsInWorld)
				return;

			var cell = self.World.Map.CellContaining(pos);
			var positionable = self.Trait<IPositionable>();
			if (self.Info.HasTraitInfo<AircraftInfo>())
				positionable.SetPosition(self, self.World.Map.CenterOfCell(cell) + new WVec(0, 0, self.CenterPosition.Z));
			else if (FreeCell(self, positionable, cell) is CPos free)
				positionable.SetPosition(self, free);
			else
				return;

			self.CancelActivity();
		}

		static CPos? FreeCell(Actor self, IPositionable positionable, CPos near) =>
			self.World.Map.FindTilesInCircle(near, 4).Where(c => positionable.CanEnterCell(c)).Select(c => (CPos?)c).FirstOrDefault();

		// The portal throws the enemies that walk into it away, each step, while it is open.
		void OpenPortal(Actor self, WPos pos, int ticks)
		{
			var world = self.World;
			var owner = self.Owner;
			for (var t = 0; t < ticks; t += Info.StepInterval)
			{
				var delay = t + 1;
				var show = t % PwTime.Ticks(40) == 0 && Info.Image != null;
				world.AddFrameEndTask(w => w.Add(new OpenRA.Effects.DelayedAction(delay, () =>
				{
					if (show)
						w.Add(new SpriteEffect(pos, w, Info.Image, Info.EffectSequence, Info.EffectPalette));

					foreach (var a in w.FindActorsInCircle(pos, Info.Radius).ToList())
					{
						if (a.IsDead || !a.IsInWorld || a.Info.HasTraitInfo<BuildingInfo>() || a.TraitOrDefault<Mobile>() is not Mobile mobile
							|| !Info.AffectsRelationships.HasRelationship(owner.RelationshipWith(a.Owner)))
							continue;

						var r = w.SharedRandom;
						var angle = new WAngle(r.Next(1024));
						var away = w.Map.CellContaining(pos + new WVec(0, -Info.PortalThrow.Length, 0).Rotate(WRot.FromYaw(angle)));
						if (FreeCell(a, mobile, away) is CPos cell)
						{
							a.CancelActivity();
							mobile.SetPosition(a, cell);
						}
					}
				})));
			}
		}

		// A harmless copy of the target, the caster's own, which vanishes after a while.
		void MakeIllusion(Actor self, Actor original, World w)
		{
			if (original.IsDead || !original.IsInWorld)
				return;

			var mobile = original.Info.TraitInfoOrDefault<MobileInfo>();
			var cell = w.Map.FindTilesInAnnulus(original.Location, 1, 3)
				.Where(c => mobile == null || mobile.CanEnterCell(w, null, c))
				.Select(c => (CPos?)c)
				.FirstOrDefault();
			if (cell == null)
				return;

			var copy = w.CreateActor(original.Info.Name,
			[
				new LocationInit(cell.Value),
				new CenterPositionInit(w.Map.CenterOfCell(cell.Value) + new WVec(0, 0, original.CenterPosition.Z)),
				new OwnerInit(self.Owner),
				new FacingInit(original.TraitOrDefault<IFacing>()?.Facing ?? WAngle.Zero),
			]);
			// Pw.exe 0x4792b2 allocates the target's type for the caster before marking the illusion.
			copy.Owner.PlayerActor.TraitOrDefault<PwMatchStatistics>()?.Trained(copy.Info);
			copy.TraitsImplementing<ExternalCondition>()
				.FirstOrDefault(c => c.Info.Condition == Info.IllusionCondition && c.CanGrantCondition(self))
				?.GrantCondition(copy, self);

			// Fake.maz +0x1ec counts 30 global 32-tick boundaries (Pw.exe 0x460986-0x4609a3).
			var period = PwTime.Ticks(32);
			w.Add(new OpenRA.Effects.DelayedAction(30 * period - w.WorldTick % period, () =>
			{
				if (copy.IsInWorld && !copy.IsDead)
					copy.Kill(copy);
			}));
		}

		// The same dead unit record returns to the active list (0x4793c5): same type, position and facing, the
		// caster's player, level and experience kept; current health and mana are the spell's share of the most
		// (0x4793cb..0x4793f7). A wild creature raised doesn't also come back wild later.
		void RaiseDead(Actor self, PwGraveyard.Grave grave, World w)
		{
			w.WorldActor.TraitOrDefault<PwRespawner>()?.Cancel(grave.ActorID);

			var inits = new TypeDictionary
			{
				new LocationInit(grave.Cell),
				new CenterPositionInit(grave.Position),
				new OwnerInit(self.Owner),
				new FacingInit(grave.Facing),
				new HealthInit(Info.ResurrectHealth),
			};
			if (grave.Level > 0)
				inits.Add(new PwLevelInit(grave.Level));
			if (grave.Experience > 0)
				inits.Add(new PwExperienceInit(grave.Experience));

			var risen = w.CreateActor(grave.Type, inits);
			risen.TraitOrDefault<PwMana>()?.SetShare(Info.ResurrectMana);
		}

		// The raised units appear on free cells around the caster, as its owner's.
		void Raise(Actor self, World w, CPos center)
		{
			if (self.IsDead || !self.IsInWorld)
				return;

			var taken = new HashSet<CPos>();
			for (var i = 0; i < Info.SummonCount; i++)
			{
				var type = Info.Summon[w.SharedRandom.Next(Info.Summon.Length)];
				var mobile = w.Map.Rules.Actors[type].TraitInfoOrDefault<MobileInfo>();
				var cell = w.Map.FindTilesInAnnulus(center, 0, 4)
					.Where(c => !taken.Contains(c) && (mobile == null || mobile.CanEnterCell(w, null, c)))
					.Select(c => (CPos?)c)
					.FirstOrDefault();
				if (cell == null)
					return;

				taken.Add(cell.Value);
				var summoned = w.CreateActor(type,
				[
					new LocationInit(cell.Value),
					new OwnerInit(self.Owner),
					new FacingInit(self.TraitOrDefault<IFacing>()?.Facing ?? WAngle.Zero),
				]);

				// Pw.exe 0x478fe8 credits each successful allocation, even for zero-cost zombies.
				summoned.Owner.PlayerActor.TraitOrDefault<PwMatchStatistics>()?.Trained(summoned.Info);
			}
		}
	}

	[Desc("Soaks up damage (Shield, Mass temper: PwSpell.Shield): while its pool lasts, hits do nothing and drain it; the ",
		"hit that empties it is absorbed too (C, Pw.exe FUN_00457d4b, unit flag 0x100). Grants Condition meanwhile.")]
	public class PwShieldInfo : TraitInfo
	{
		[GrantedConditionReference]
		public readonly string Condition = "shielded";

		public override object Create(ActorInitializer init) { return new PwShield(init.Self, this); }
	}

	public class PwShield : IDamageModifier, ITick
	{
		readonly Actor actor;
		readonly PwShieldInfo info;
		int ticks, token = Actor.InvalidConditionToken;

		public PwShield(Actor actor, PwShieldInfo info)
		{
			this.actor = actor;
			this.info = info;
		}

		public int Pool { get; private set; }

		// A new shield replaces a weaker one; ticks 0 lasts until used up.
		public void Grant(int amount, int duration)
		{
			if (amount < Pool)
				return;

			Pool = amount;
			ticks = duration;
			if (token == Actor.InvalidConditionToken)
				token = actor.GrantCondition(info.Condition);
		}

		void End()
		{
			Pool = 0;
			if (token != Actor.InvalidConditionToken)
				token = actor.RevokeCondition(token);
		}

		int IDamageModifier.GetDamageModifier(Actor attacker, Damage damage)
		{
			if (Pool <= 0 || damage == null || damage.Value <= 0)
				return 100;

			Pool -= damage.Value;
			if (Pool <= 0)
				End();

			return 0;
		}

		void ITick.Tick(Actor self)
		{
			if (Pool > 0 && ticks > 0 && --ticks == 0)
				End();
		}
	}

	[Desc("Attach to the world: the dead units whose bodies still lie (PwBody), which Resurrect (PwSpell) raises.")]
	public class PwGraveyardInfo : TraitInfo
	{
		[Desc("Bodies kept at most, the oldest forgotten first. The original's OBC pool has 2,048 slots.")]
		public readonly int Capacity = 2048;

		public override object Create(ActorInitializer init) { return new PwGraveyard(this); }
	}

	public class PwGraveyard
	{
		// A body: open from the death until its time is up (Expires, a world tick) or Resurrect takes it.
		public sealed class Grave
		{
			public readonly string Type;
			public readonly uint ActorID;
			public readonly CPos Cell;
			public readonly WPos Position;
			public readonly WAngle Facing;
			public readonly int Tick;
			public readonly int Expires;
			public readonly int[] Collision;
			public readonly int Level;
			public readonly int Experience;
			public bool Taken { get; private set; }

			public Grave(Actor dead, int lifetime, int[] collision)
			{
				Type = dead.Info.Name;
				ActorID = dead.ActorID;
				Cell = dead.Location;
				Position = dead.CenterPosition;
				Facing = dead.TraitOrDefault<IFacing>()?.Facing ?? WAngle.Zero;
				Tick = dead.World.WorldTick;
				Expires = Tick + lifetime;
				Collision = collision;
				var levels = dead.TraitOrDefault<PwLevels>();
				Level = levels?.Level ?? 0;
				Experience = levels?.Experience ?? 0;
			}

			public bool IsOpen(int now) => !Taken && now < Expires;

			public void Take() => Taken = true;
		}

		readonly PwGraveyardInfo info;
		readonly List<Grave> graves = [];

		// CanRaise, worked out once a tick: the player and the answer.
		int raiseTick = -1;
		Player raisePlayer;
		bool raiseAnswer;

		public PwGraveyard(PwGraveyardInfo info)
		{
			this.info = info;
		}

		public Grave Bury(Actor dead, int lifetime, int[] collision)
		{
			var now = dead.World.WorldTick;
			graves.RemoveAll(g => !g.IsOpen(now));
			var grave = new Grave(dead, lifetime, collision);
			graves.Add(grave);
			if (graves.Count > info.Capacity)
				graves.RemoveAt(0);

			return grave;
		}

		// The bodies lying now that the player sees (the AI looks for one to raise).
		public IEnumerable<Grave> Open(World world, Player viewer) =>
			graves.Where(g => g.IsOpen(world.WorldTick) && (viewer == null || viewer.Shroud.IsVisible(g.Position)));

		// The dead unit under the click, seen by the player: Pw.exe 0x475104 walks the dead list newest first and
		// hit-tests the click point against the type's collision rectangle (.chr 0x360..0x36c, pixels).
		public Grave Find(World world, Player viewer, WPos pos)
		{
			for (var i = graves.Count - 1; i >= 0; i--)
			{
				var grave = graves[i];
				if (!grave.IsOpen(world.WorldTick) || (viewer != null && !viewer.Shroud.IsVisible(grave.Position)))
					continue;

				var collision = grave.Collision;
				if (collision == null || collision.Length < 4)
					continue;

				var left = grave.Position.X + collision[0] * 32L;
				var top = grave.Position.Y + collision[1] * 32L;
				var right = left + collision[2] * 32L;
				var bottom = top + collision[3] * 32L;
				if (pos.X < left || pos.X > right || pos.Y < top || pos.Y > bottom)
					continue;

				return grave;
			}

			return null;
		}

		// The player owns a unit with Resurrect (an AngelElf): the marks of the dead that leave no body are shown to it.
		public bool CanRaise(World world, Player player)
		{
			if (player == null)
				return false;

			if (raiseTick != world.WorldTick || raisePlayer != player)
			{
				raiseTick = world.WorldTick;
				raisePlayer = player;
				raiseAnswer = world.ActorsWithTrait<PwSpell>()
					.Any(p => p.Actor.Owner == player && p.Trait.Info.Resurrect && !p.Actor.IsDead);
			}

			return raiseAnswer;
		}

		public void Take(Grave grave)
		{
			grave.Take();
			graves.Remove(grave);
		}
	}
}
