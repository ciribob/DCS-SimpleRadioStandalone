-- Version VersionPrefix
-- Loaded by Scripts\Hooks\DCS-SRS-hook.lua

package.path = package.path .. ";.\\LuaSocket\\?.lua;"
package.cpath = package.cpath .. ";.\\LuaSocket\\?.dll;"

local socket = require("socket")
local log = require("log")
local terrain = require("terrain")

local LOS = {}

LOS.RECEIVE_PORT = 9086
LOS.SEND_TO_PORT = 9085
LOS.FRAME_BUDGET = 0.001 -- seconds of simulation-frame time to spend on LOS checks
LOS.unicast = true -- DONT CHANGE THIS

function LOS.log(str)
    log.write("SRS-LOS", log.INFO, str)
end

function LOS.error(str)
    log.write("SRS-LOS", log.ERROR, str)
end

function LOS.debug(str)
    log.write("SRS-LOS", log.DEBUG, str)
end

LOS.log("Loading SimpleRadio Standalone Line of Sight...")

if terrain ~= nil then
    LOS.debug("Loaded Terrain - SimpleRadio Standalone Line of Sight!")
end

local _running = false
local _sendSocket = nil
local _receiveSocket = nil
local _queue = {}
local _active = nil
local _lastRidges = {}
local _lastKnownPos = { x = 0, y = 0, z = 0 }

local LOS_EARTH = 2 * 6378100 * 4 / 3 -- twice the effective Earth radius, 4/3 for atmospheric refraction
local LOS_ANTENNA = 3
local LOS_SEA_SAMPLES = 10

local RIDGE_LINE_LENGTH = 15000
local RIDGE_SHORTEST = 250
local RIDGE_MIN_SAMPLE = RIDGE_SHORTEST / 2
local RIDGE_MARGIN = 5
local RIDGE_GROUND_SAMPLES = 8

local function losPause()
    if coroutine.running() then
        coroutine.yield()
    end
end

-- Point-sampling ridge search.
local function losGroundHeight(x, z)
    local y = terrain.GetHeight(x, z)
    losPause()
    return y
end

local function findRidges(me, other, last)
    local dx, dz = other.x - me.x, other.z - me.z
    local distance = math.sqrt(dx * dx + dz * dz)
    if distance < RIDGE_SHORTEST then
        return nil
    end

    local myY, otherY = me.y + LOS_ANTENNA, other.y + LOS_ANTENNA
    local function bulge(s)
        return s * (distance - s) / LOS_EARTH
    end
    local function groundAt(s)
        return losGroundHeight(me.x + dx * s / distance, me.z + dz * s / distance)
    end

    -- DCS maps are flat, so one long terrain.isVisible ray would see straight through
    -- the Earth's horizon. Check the segment in short pieces instead, lowering each
    -- piece's endpoints by the curvature bulge at those distances. The raycast then
    -- follows the curved path closely enough, while each piece stays at most
    -- RIDGE_LINE_LENGTH long.
    local function segmentHasLineOfSight(s1, y1, s2, y2)
        if s2 <= s1 then
            return true
        end
        local lines = math.ceil((s2 - s1) / RIDGE_LINE_LENGTH)
        local a, ya = s1, y1
        for i = 1, lines do
            local b = s1 + (s2 - s1) * i / lines
            local yb = y1 + (y2 - y1) * i / lines
            local pieceVisible = terrain.isVisible(
                me.x + dx * a / distance,
                ya - bulge(a),
                me.z + dz * a / distance,
                me.x + dx * b / distance,
                yb - bulge(b),
                me.z + dz * b / distance
            )
            losPause()
            if not pieceVisible then
                return false
            end
            a, ya = b, yb
        end
        return true
    end

    -- DCS is flat, so this one ray does not see the Earth's horizon; smooth-earth loss covers that.
    -- Only terrain above the straight line needs the ridge search.
    local directVisible = terrain.isVisible(me.x, myY, me.z, other.x, otherY, other.z)
    losPause()
    if directVisible then
        return nil
    end

    local mySlope, otherSlope = -math.huge, -math.huge
    local myRidge, theirRidge = 0.5, 0.5
    local function addGround(s)
        local y = groundAt(s) + bulge(s)
        local fromMe, fromOther = (y - myY) / s, (y - otherY) / (distance - s)
        if fromMe > mySlope then
            mySlope, myRidge = fromMe, s / distance
        end
        if fromOther > otherSlope then
            otherSlope, theirRidge = fromOther, s / distance
        end
    end
    local function limit(s)
        return math.min(myY + mySlope * s, otherY + otherSlope * (distance - s)) + RIDGE_MARGIN
    end

    -- The fraction came from an earlier path. If the new path is shorter, the same
    -- fraction can land very close to an endpoint. Also reject a cached value outside [0, 1].
    local function validSeed(fraction)
        if fraction < 0 or fraction > 1 then
            return false
        end
        local s = fraction * distance
        return s >= RIDGE_MIN_SAMPLE and s <= distance - RIDGE_MIN_SAMPLE
    end

    if last and validSeed(last.myRidge) and validSeed(last.theirRidge) then
        addGround(last.myRidge * distance)
        addGround(last.theirRidge * distance)
    else
        addGround(distance / 2)
    end

    local pieces, nextPiece = { { 0, distance } }, 1
    while pieces[nextPiece] do
        local from, to = pieces[nextPiece][1], pieces[nextPiece][2]
        nextPiece = nextPiece + 1
        if to - from > RIDGE_SHORTEST and not segmentHasLineOfSight(from, limit(from), to, limit(to)) then
            local middle = (from + to) / 2
            addGround(middle)
            pieces[#pieces + 1] = { from, middle }
            pieces[#pieces + 1] = { middle, to }
        end
    end

    local n, sumS, sumY, sumSS, sumSY, first, final = RIDGE_GROUND_SAMPLES, 0, 0, 0, 0, nil, nil
    for i = 0, n - 1 do
        local s = i / (n - 1)
        local y = groundAt(s * distance)
        first, final = first or y, y
        sumS, sumY, sumSS, sumSY = sumS + s, sumY + y, sumSS + s * s, sumSY + s * y
    end
    local rise = (n * sumSY - sumS * sumY) / (n * sumSS - sumS * sumS)
    local start = (sumY - rise * sumS) / n

    return {
        mine = math.max(0, otherY + otherSlope * distance - myY),
        theirs = math.max(0, myY + mySlope * distance - otherY),
        myRidge = myRidge,
        theirRidge = theirRidge,
        myHeight = myY - math.min(start, first),
        theirHeight = otherY - math.min(start + rise, final),
    }
end

local function losSeaShare(me, other)
    local seaSamples = 0
    for i = 1, LOS_SEA_SAMPLES do
        local s = (i - 0.5) / LOS_SEA_SAMPLES
        local x, z = me.x + (other.x - me.x) * s, me.z + (other.z - me.z) * s
        if terrain.GetSurfaceType(x, z) == "sea" then
            seaSamples = seaSamples + 1
        end
    end
    return seaSamples / LOS_SEA_SAMPLES
end

local function losBuildResult(ridges, me, other)
    local seaShare = losSeaShare(me, other)
    if not ridges then
        return { clear = true, seaShare = seaShare }
    end

    local dx, dz = other.x - me.x, other.z - me.z
    local distance = math.max(1, math.sqrt(dx * dx + dz * dz))
    return {
        clear = false,
        edge = math.sqrt(2 * ridges.mine * ridges.theirs / distance),
        myHeight = ridges.myHeight,
        otherHeight = ridges.theirHeight,
        seaShare = seaShare,
    }
end

local function losSendResult(request, result)
    local payload = {
        id = request.id,
        seq = request.seq,
        clear = result.clear or false,
        myPosition = result.myPosition,
        theirPosition = result.theirPosition,
    }
    if result.clear then
        payload.seaShare = result.seaShare
    else
        payload.edge = result.edge
        payload.myHeight = result.myHeight
        payload.otherHeight = result.otherHeight
        payload.seaShare = result.seaShare
    end

    local byteData = net.lua2json({ payload }) .. " \n"
    if LOS.unicast then
        socket.try(_sendSocket:sendto(byteData, "127.0.0.1", LOS.SEND_TO_PORT))
    else
        socket.try(_sendSocket:sendto(byteData, "127.255.255.255", LOS.SEND_TO_PORT))
    end
end

local function losDrainRequests()
    while true do
        local received = _receiveSocket:receive()
        if not received then
            return
        end
        local decoded = net.json2lua(received)
        if decoded then
            for _, request in ipairs(decoded) do
                if request.id and request.seq then
                    local replaced = false
                    for i, queued in ipairs(_queue) do
                        if queued.id == request.id then
                            _queue[i] = request
                            replaced = true
                            break
                        end
                    end
                    if not replaced then
                        _queue[#_queue + 1] = request
                    end
                end
            end
        end
    end
end

local function losTargetPosition(request)
    local object = Export.LoGetObjectById(request.unitId)
    if object then
        local position = object.Position
        return { x = position.x, y = position.y, z = position.z }
    end

    local point = Export.LoGeoCoordinatesToLoCoordinates(request.position.lng, request.position.lat)
    return { x = point.x, y = request.position.alt, z = point.z }
end

local function losOwnPosition()
    local data = Export.LoGetSelfData()
    if data ~= nil and data.Position ~= nil then
        _lastKnownPos = { x = data.Position.x, y = data.Position.y, z = data.Position.z }
    end

    return { x = _lastKnownPos.x, y = _lastKnownPos.y, z = _lastKnownPos.z }
end

local function losStartActive(request)
    local me = losOwnPosition()
    local other = losTargetPosition(request)

    return {
        request = request,
        me = me,
        other = other,
        coroutine = coroutine.create(function()
            return findRidges(me, other, _lastRidges[request.id])
        end),
    }
end

local function losComplete(active, result)
    _active = nil
    if result and not result.clear then
        _lastRidges[active.request.id] = {
            myRidge = result.myRidge,
            theirRidge = result.theirRidge,
        }
    end

    local myGeo = Export.LoLoCoordinatesToGeoCoordinates(active.me.x, active.me.z)
    local theirGeo = Export.LoLoCoordinatesToGeoCoordinates(active.other.x, active.other.z)
    result.myPosition = { lat = myGeo.latitude, lng = myGeo.longitude, alt = active.me.y }
    result.theirPosition = { lat = theirGeo.latitude, lng = theirGeo.longitude, alt = active.other.y }

    losSendResult(active.request, result)
end

local function readLOSSocket()
    local frameStart = DCS.getRealTime()
    losDrainRequests()

    if not _active then
        if #_queue == 0 then
            return
        end
        _active = losStartActive(table.remove(_queue, 1))
    end
    local active = _active

    while active.coroutine and DCS.getRealTime() - frameStart < LOS.FRAME_BUDGET do
        local ok, ridges = coroutine.resume(active.coroutine)
        if not ok then
            LOS.error("Error checking LOS: " .. tostring(ridges))
            _active = nil
            return
        end

        if coroutine.status(active.coroutine) == "dead" then
            local result = losBuildResult(ridges, active.me, active.other)
            result.myRidge = ridges and ridges.myRidge or nil
            result.theirRidge = ridges and ridges.theirRidge or nil
            losComplete(active, result)
            return
        end
    end
end

function LOS.onSimulationStart()
    LOS.onSimulationStop()

    _sendSocket = socket.udp()
    _receiveSocket = socket.udp()

    -- bind for listening for LOS info
    local bound, bindError = _receiveSocket:setsockname("*", LOS.RECEIVE_PORT)
    if not bound then
        LOS.error("Can't listen for line of sight requests: " .. tostring(bindError))
    end
    _receiveSocket:settimeout(0)

    _lastKnownPos = { x = 0, y = 0, z = 0 }
    _queue = {}
    _active = nil
    _lastRidges = {}
    _running = true
end

function LOS.onSimulationFrame()
    if not _running then
        return
    end

    local status, result = pcall(readLOSSocket)
    if not status then
        LOS.error("ERROR readLOSSocket SRS: " .. tostring(result))
    end
end

function LOS.onSimulationStop()
    if not _running then
        return
    end

    _running = false

    if _sendSocket then
        _sendSocket:close()
    end
    if _receiveSocket then
        _receiveSocket:close()
    end

    _sendSocket = nil
    _receiveSocket = nil
    _lastKnownPos = { x = 0, y = 0, z = 0 }
    _queue = {}
    _active = nil
    _lastRidges = {}
end

DCS.setUserCallbacks(LOS)

LOS.log("Loaded SimpleRadio Standalone Line of Sight version: VersionPrefix")

return LOS
