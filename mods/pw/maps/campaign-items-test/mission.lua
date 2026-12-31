-- Mission fixture for the campaign script (scripts/campaign.lua) in campaign-items-test.
-- Action values come from OPW-47i db/campaign.json:
-- E05 trigger 8: Action = { Type = 2, 1, 1022, 2, 0, 0 } (item 22 at location 2);
-- P11 trigger 13: Action = { Type = 2, 1, 1018, 4, 0, 0 } (item 18 at location 4).
Mission = {
    Human = "Human",
    Players = { [0] = "Human" },
    Cash = { Human = 1000 },
    Objective = "objective",
    Ending = nil,
    Camera = { 2, 2 },
    Locations = {
        -- Rectangle centres land on cell centres: (304,304) -> cell (10,10), (592,304) -> cell (19,10).
        [2] = { 288, 288, 320, 320 },
        [4] = { 576, 288, 608, 320 },
    },
    Types = {},
    Teams = {},
    Triggers = {
        [0] = {
            Name = "E05 action 2: item 22 at location 2",
            Condition = { Type = 0, 0, 0, 0, 0 },
            Action = { Type = 2, 1, 1022, 2, 0, 0 },
        },
        [1] = {
            Name = "P11 action 2: item 18 at location 4",
            Condition = { Type = 1, 20, 0, 0, 0 },
            Action = { Type = 2, 1, 1018, 4, 0, 0 },
        },
    },
}
