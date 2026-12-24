-- Version VersionPrefix
-- Loads SRS into DCS. Scripts\Hooks\DCS-SRS-hook.lua runs this once, when DCS starts.

local lfs = require("lfs")

local MOD_FOLDER = lfs.writedir() .. [[Mods\Services\DCS-SRS\]]

package.path = package.path .. ";.\\LuaSocket\\?.lua;"
package.cpath = package.cpath .. ";.\\LuaSocket\\?.dll;"
package.cpath = package.cpath .. ";" .. MOD_FOLDER .. "bin\\lua-?.dll;"

-- Shared by all of the scripts. The aircraft modules and other mods' plugins are given it too.
local SR = {}

-- Stops at the first script that fails, as the later ones need it
local function loadScripts(scripts)
    local ok, err = pcall(function()
        for _, script in ipairs(scripts) do
            assert(loadfile(MOD_FOLDER .. [[Scripts\]] .. script))(SR)
        end
    end)
    if not ok then
        log.write("SRS", log.ERROR, "Failed to load SRS: " .. tostring(err))
    end
end

loadScripts({
    "helpers.lua",
    "cockpit.lua",
    "line-of-sight.lua",
    "plugins.lua",
    "export.lua",
    "player-info.lua",
    "chat.lua",
})

-- Separate, so that the radios and the overlay still work if the other one fails. Loads controls.lua.
loadScripts({ "overlay.lua" })
