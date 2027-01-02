-- Hook to load SRS GameGUI for getting current user coalition and multiplayer name
local scripts = {
    "DCS-SRSGameGUI.lua",
    "DCS-SRS-OverlayGameGUI.lua",
    "DCS-SRS-LineOfSightHook.lua",
}

for _, script in ipairs(scripts) do
    local status, result = pcall(function()
        local dcsSr = require("lfs")
        dofile(dcsSr.writedir() .. [[Mods\Services\DCS-SRS\Scripts\]] .. script)
    end)
    if not status then
        net.log(result)
    end
end
