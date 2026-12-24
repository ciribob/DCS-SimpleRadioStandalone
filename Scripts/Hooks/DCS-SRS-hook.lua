-- Loads SRS into DCS
local status, result = pcall(function()
    local lfs = require("lfs")
    dofile(lfs.writedir() .. [[Mods\Services\DCS-SRS\Scripts\main.lua]])
end)

if not status then
    net.log(result)
end
