local oldTeam = Team
local previous = {}
Team = function(index)
    local members = oldTeam(index)
    if previous[index] ~= #members then
        print("COUNT " .. Now .. " " .. index .. " " .. #members)
        previous[index] = #members
    end
    return members
end
