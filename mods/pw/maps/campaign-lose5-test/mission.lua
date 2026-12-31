-- Controlled campaign defeat fixture: action 5 loses at original tick 2.
Mission = {
	Human = "Primitive",
	Players = { [0] = "Primitive", [8] = "Creeps" },
	Cash = { Primitive = 1000 },
	Objective = "objective",
	Ending = "ending",
	Camera = { 5, 5 },
	Locations = { },
	Types = { },
	Teams = { },
	Triggers = {
		[0] = { Name = "Lose 5", Condition = { Type = 1, 2, 0, 0, 0 }, Action = { Type = 5, 0, 0, 0, 0, 0 } },
	},
}
