-- Version VersionPrefix
-- Loads SRS into DCS. Scripts\Hooks\DCS-SRS-hook.lua runs this once, when DCS starts.

local lfs = require("lfs")

local MOD_FOLDER = lfs.writedir() .. [[Mods\Services\DCS-SRS\]]

package.path = package.path .. ";.\\LuaSocket\\?.lua;"
package.cpath = package.cpath .. ";.\\LuaSocket\\?.dll;"
package.cpath = package.cpath .. ";" .. MOD_FOLDER .. "bin\\lua-?.dll;"

-- Shared by all of the scripts. The aircraft modules and other mods' plugins are given it too.
local SR = {}

log.write("SRS", log.INFO, "Loading SRS VersionPrefix")

-- Each call is separate: if a script fails, the rest of its list is skipped but the other lists still load
local function loadScripts(scripts)
    local ok, err = pcall(function()
        for _, script in ipairs(scripts) do
            assert(loadfile(MOD_FOLDER .. [[Scripts\]] .. script))(SR)
        end
    end)
    if not ok then
        log.write("SRS", log.ERROR, "Failed to load: " .. tostring(err))
    end
    return ok
end

-- The radios and chat all use helpers.lua
if loadScripts({ "helpers.lua" }) then
    loadScripts({
        "cockpit.lua",
        "line-of-sight.lua",
        "plugins.lua",
        "export.lua",
        "mission.lua",
        "player-info.lua",
    })

    loadScripts({ "chat.lua" })
end

loadScripts({ "overlay.lua" }) -- loads controls.lua

log.write("SRS", log.INFO, "Finished loading SRS")
