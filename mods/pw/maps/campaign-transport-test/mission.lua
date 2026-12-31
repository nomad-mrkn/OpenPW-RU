-- Demon 01 trigger 36 checks the life of a single named hero.
Mission = {
	Human = "Demon",
	Players = { [7] = "Demon", [8] = "Creeps" },
	Cash = { Demon = 1000 },
	Objective = "objective",
	Camera = { 8, 8 },
	Locations = { [0] = { 0, 0, 1024, 1024 } },
	Teams = {
		[0] = { "Unit2", "Unit103" },
		[2] = { "Unit2" },
	},
	Triggers = {
		[0] = { Name = "One survivor", Condition = { Type = 18, 1, 0 }, Action = { Type = 15, 7, 1234 } },
		[7] = { Name = "Hide during boarding", Condition = { Type = 1, 11 }, Action = { Type = 23, 2 } },
		[8] = { Name = "Show boarded hero", Condition = { Type = 20, 7, 1 }, Action = { Type = 22, 2 } },
		[35] = { Name = "Trigger 36", Condition = { Type = 17, 2 }, Action = { Type = 4 } },
	},
}
