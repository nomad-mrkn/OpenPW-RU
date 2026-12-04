# OPW-32b Chief ability slot lifetime

The tick 1024 Primitive Mission 1 run recorded `ShowAbility` evaluating readiness for destroyed Chief actor 334. The cause of the Chief's destruction in that run is unverified. The regression assumes disposal of an otherwise healthy selected Chief is sufficient to recreate the slot failure.

OpenRA ticks the UI before the simulation. Disposal runs at frame end, removes the actor from the world and deletes its traits. The selection trait drops actors outside the world on its next simulation tick. During that interval the ability slot can still invoke its readiness callback, and a tooltip or a button with mouse focus can retain callbacks independently of slot visibility. The same stale slot can survive until the command panel's next UI tick.

The slot checks the caster's lifetime when rendering, checking readiness, reading tooltip and mana text, and entering targeting mode. The normal visibility predicate is restored when the panel lays out commands for the current selection.

The ReleaseCheats `opw32-caster-lifetime` fixture uses the converted Primitive Mission 1 map and grants Fall out via `PwUpgrades.Complete`. A second Chief supplies the disposal target while the named mission Chief stays alive. The fixture checks locked and unlocked tooltips, the mana threshold and the order produced for a live caster. It holds the button while the selected Chief is disposed and runs the callbacks from a later frame-end task before selection cleanup. It checks the empty panel after the next selection update and the first slot's reuse when a spear fighter is selected.
