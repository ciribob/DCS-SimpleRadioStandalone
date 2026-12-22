-- Version VersionPrefix
-- Runs the radio export (DCS-SimpleRadioStandalone.lua) from the GameGUI environment, so SRS doesn't need Export.lua.
-- Loaded by DCS-SRSGameGUI.lua, which passes on DCS's callbacks.
--
-- The export and the aircraft modules, including third party SRS\autoload.lua files, call Export.lua's functions as
-- globals. They run in their own environment that provides them:
--   LoGetSelfData, GetDevice and the rest of the Export API come from GameGUI's Export table
--   list_indication, list_cockpit_params and get_param_handle come from lua-srs.dll, as GameGUI doesn't have them

local lfs = require('lfs')

local Cockpit = {}

local SCRIPTS = lfs.writedir() .. [[Mods\Services\DCS-SRS\]]
local SEND_INTERVAL = 0.2

local function logError(str)
    log.write('SRS-export', log.ERROR, str)
end

-- each message once, as these can happen on every read
local reported = {}
local function logErrorOnce(str)
    if not reported[str] then
        reported[str] = true
        logError(str)
    end
end

local native = nil

local function loadNative()
    local open, err = package.loadlib(SCRIPTS .. [[bin\lua-srs.dll]], "luaopen_srs_cockpit")
    if not open then
        return logError("Can't read cockpit displays: " .. tostring(err))
    end

    local ok, lib, message = pcall(open)
    if not ok or type(lib) ~= 'table' then
        return logError("Can't read cockpit displays: " .. tostring(message or lib))
    end

    ok, message = lib.available()
    if not ok then
        return logError("Can't read cockpit displays: " .. tostring(message))
    end

    native = lib
end

-- DCS's cockpit functions must only be used while there's a cockpit. GetDevice returns a number once ejected.
local function inCockpit()
    local ok, panel = pcall(Export.GetDevice, 0)
    return ok and panel ~= nil and type(panel) ~= 'number'
end

-- What Export.lua's version returns when there's nothing to read is used for failures too, so that
-- an exporter can still send its radios.
local function readNative(name, default, ...)
    if not native or not inCockpit() then
        return default
    end

    local value, message = native[name](...)
    if value == nil then
        logErrorOnce(name .. " failed: " .. tostring(message))
        return default
    end
    return value
end

local function createEnvironment()
    local env = {}

    env.list_indication = function(id)
        return readNative("list_indication", "", id)
    end

    env.list_cockpit_params = function()
        return readNative("list_cockpit_params", "")
    end

    env.get_param_handle = function(name)
        return {
            get = function()
                return readNative("get_param", 0, name)
            end
        }
    end

    -- loadfile and dofile normally give the chunk the real globals
    env.loadfile = function(path)
        local chunk, err = loadfile(path)
        if chunk then
            setfenv(chunk, env)
        end
        return chunk, err
    end

    env.dofile = function(path)
        local chunk, err = env.loadfile(path)
        if not chunk then
            error(err, 2)
        end
        return chunk()
    end

    env._G = env

    return setmetatable(env, {
        __index = function(_, key)
            local value = _G[key]
            if value == nil and Export then
                value = Export[key]
            end
            return value
        end
    })
end

local SR = nil
local nextSend = 0
local lastSeat = nil

-- getSlot: returns the player's multiplayer slot and the seat it implies
-- onSeatChanged: called when the player moves to another seat
function Cockpit.init(getSlot, onSeatChanged)
    Cockpit.getSlot = getSlot
    Cockpit.onSeatChanged = onSeatChanged
    loadNative()
end

-- Loaded again for each mission, as DCS does for Export.lua: aircraft modules keep state in local variables
function Cockpit.start()
    Cockpit.stop()

    local chunk, err = createEnvironment().loadfile(SCRIPTS .. [[Scripts\DCS-SimpleRadioStandalone.lua]])
    if not chunk then
        return logError("Failed to load the radio export: " .. tostring(err))
    end

    local ok, result = pcall(chunk, Cockpit)
    if not ok then
        return logError("Failed to start the radio export: " .. tostring(result))
    end

    SR = result
    nextSend = 0
end

function Cockpit.frame(now)
    if not SR then
        return
    end

    local ok, err = pcall(SR.readLOSSocket)
    if not ok then
        SR.error('readLOSSocket SRS: ' .. SR.debugDump(err))
    end

    -- the tolerance stops rounding from delaying a send by a whole frame
    if nextSend - now >= 0.01 then
        return
    end
    nextSend = now + SEND_INTERVAL

    ok, err = pcall(SR.exporter)
    if not ok then
        SR.error(SR.debugDump(err))
    end

    if SR.lastKnownSeat ~= lastSeat then
        lastSeat = SR.lastKnownSeat
        Cockpit.onSeatChanged()
    end
end

function Cockpit.stop()
    if SR then
        pcall(SR.close)
        SR = nil
    end
    lastSeat = nil

    if native then
        native.close()
    end
end

-- The seat being exported, or nil if nothing is
function Cockpit.getSeat()
    return lastSeat
end

return Cockpit
