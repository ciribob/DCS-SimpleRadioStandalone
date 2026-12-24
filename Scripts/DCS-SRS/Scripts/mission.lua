-- Version VersionPrefix
-- Starts, runs and stops the radio export and line of sight checks for each mission. Loaded by main.lua.

local SR = ...

local SEND_INTERVAL = 0.2 -- seconds

local Mission = {}

local _running = false
local _nextSend = 0

function Mission.onSimulationStart()
    Mission.onSimulationStop()

    SR.startExport()
    SR.openLOS()
    _running = true -- set before anything else can fail, so that onSimulationStop always closes the sockets

    SR.clearSpecialOptions()
    SR.clearReportedErrors()

    _nextSend = 0

    -- Load the modules again for each mission, because they keep state in local variables
    SR.LoadModsPlugins()
end

function Mission.onSimulationFrame()
    if not _running then
        return
    end

    local _status, _result = pcall(SR.readLOSSocket)
    if not _status then
        SR.error('ERROR readLOSSocket SRS: ' .. SR.debugDump(_result))
    end

    -- the tolerance stops rounding from delaying a send by a whole frame
    local _now = DCS.getRealTime()
    if _now > _nextSend - 0.01 then
        _nextSend = _now + SEND_INTERVAL

        _status, _result = pcall(SR.exporter)
        if not _status then
            SR.error('ERROR exporter SRS: ' .. SR.debugDump(_result))
        end
    end
end

function Mission.onSimulationStop()
    if not _running then
        return
    end

    _running = false

    SR.stopExport()
    SR.closeLOS()
    SR.closeCockpit()
end

DCS.setUserCallbacks(Mission)
