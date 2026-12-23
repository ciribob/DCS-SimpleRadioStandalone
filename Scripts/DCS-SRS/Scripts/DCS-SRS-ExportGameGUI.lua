-- Version VersionPrefix
-- Runs the radio export (DCS-SimpleRadioStandalone.lua) in the GameGUI environment. Loaded by DCS-SRSGameGUI.lua.

local lfs = require('lfs')

local EXPORT_SCRIPT = lfs.writedir() .. [[Mods\Services\DCS-SRS\Scripts\DCS-SimpleRadioStandalone.lua]]
local SEND_INTERVAL = 0.2

local function logError(str)
    log.write('SRS-export', log.ERROR, str)
end

-- lua-srs.dll reads the cockpit displays and parameters
local _, cockpit = pcall(require, "srs.cockpit")
if type(cockpit) ~= 'table' then
    logError("Can't read cockpit displays: " .. tostring(cockpit))

    -- as if every display was off, so that everything else is still sent
    cockpit = {
        list_indication = function() return "" end,
        list_cockpit_params = function() return "" end,
        get_param = function() return 0 end,
        close = function() end,
    }
end

-- The aircraft modules, including other mods' SRS\autoload.lua, use Export.lua's functions as globals.
-- DCS gives each hook file its own environment, but scripts it loads with dofile or loadfile run in the shared one.
-- So the export gets an environment here, to keep those globals away from other hooks.
local function createEnvironment()
    local env = setmetatable({}, { __index = function(_, key) return _G[key] or Export[key] end })

    -- these aren't in GameGUI's Export table
    env.list_indication = function(id) return assert(cockpit.list_indication(id)) end
    env.list_cockpit_params = function() return assert(cockpit.list_cockpit_params()) end
    env.get_param_handle = function(name)
        return { get = function() return assert(cockpit.get_param(name)) end }
    end

    -- scripts loaded by the ones in here need the same environment
    env.loadfile = function(path)
        local chunk, err = loadfile(path)
        return chunk and setfenv(chunk, env), err
    end
    env.dofile = function(path) return assert(env.loadfile(path))() end

    return env
end

local RadioExport = {}

local SR = nil
local nextSend = 0

-- getSlot: returns the player's multiplayer slot and the seat it implies
-- Loads the scripts again for each mission, as DCS does for Export.lua: aircraft modules keep state in local variables
function RadioExport.start(getSlot)
    RadioExport.stop()

    local ok, result = pcall(function() return assert(createEnvironment().loadfile(EXPORT_SCRIPT))(getSlot) end)
    if not ok then
        return logError("Couldn't start the radio export: " .. tostring(result))
    end

    SR = result
    nextSend = 0
end

function RadioExport.frame(now)
    if not SR then
        return
    end

    local ok, err = pcall(SR.readLOSSocket)
    if not ok then
        logError("readLOSSocket: " .. tostring(err))
    end

    -- the tolerance stops rounding from delaying a send by a whole frame
    if nextSend - now < 0.01 then
        nextSend = now + SEND_INTERVAL

        ok, err = pcall(SR.exporter)
        if not ok then
            logError("exporter: " .. tostring(err))
        end
    end
end

function RadioExport.stop()
    if SR then
        SR.close()
        SR = nil
    end

    cockpit.close()
end

-- The seat being exported, or nil if nothing is
function RadioExport.getSeat()
    return SR and SR.lastKnownSeat
end

return RadioExport
