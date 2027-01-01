"""Check both skirmish spell policies against the installed rules without the OPW-47 databases."""

import unittest

from test_ai_skirmish_parity import ROOT, child, parse_miniyaml


def value(node, key, default=""):
    field = child(node, key)
    return field["value"] if field else default


def names(raw):
    return {name.strip() for name in raw.split(",") if name.strip()}


class SkirmishSpellSafety(unittest.TestCase):
    def test_demon_spell_selection(self):
        rules = ROOT / "mods/pw/rules"
        player = child(parse_miniyaml((rules / "ai.yaml").read_text(encoding="utf-8")), "player")
        units = parse_miniyaml((rules / "demon/units.yaml").read_text(encoding="utf-8"))
        spells = {
            value(spell, "Name"): spell
            for unit in units["children"] for spell in unit["children"]
            if spell["key"].startswith("PwSpell@")
        }
        self.assertEqual(set(spells), {"stone-curse", "rise-death", "suicide", "noxious-gas", "quake"})
        for difficulty in ("easy", "medium"):
            with self.subTest(difficulty=difficulty):
                module = child(player, "PwSpellBotModule@" + difficulty)
                self.assertIsNotNone(module)
                # An empty filter authorizes every spell in PwSpellBotModule.
                allowed = names(value(module, "Spells")) or set(spells)
                selected = allowed.intersection(spells)
                for name in selected:
                    spell = spells[name]
                    if int(value(spell, "Damage", "0")) > 0:
                        self.assertNotIn("Ally", names(value(spell, "AffectsRelationships", "Enemy, Neutral")), name)
                    self.assertNotEqual(value(spell, "KillsCaster").lower(), "true", name)
                # Pw.exe 0x479aab and 0x479abb dispatch these two during an attack.
                self.assertEqual(selected, {"stone-curse", "rise-death"})


if __name__ == "__main__":
    unittest.main()
