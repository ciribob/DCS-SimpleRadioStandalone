-- Version VersionPrefix
-- Special thanks to Cap. Zeen, Tarres and Splash for all the help
-- with getting the radio information :)
-- Run the installer to correctly install this file

-- Sends the aircraft's radios to the SRS client. Loaded by main.lua.

local SR = ...

SR.RADIO_SEND_TO_PORT = 9084

SR.unicast = true --DONT CHANGE THIS

SR.SEND_INTERVAL = 0.2 -- seconds

SR.lastKnownPos = { x = 0, y = 0, z = 0 }
SR.lastKnownSeat = 0
SR.lastKnownSlot = ''

SR.LastKnownUnitId = "" -- used for a10c volume
SR.LastKnownUnitType = ""    -- used for F/A-18C ENT button

SR.log("Loading SimpleRadio Standalone Export...")

local socket = require("socket")

SR.fc3 = {}
SR.fc3["A-10A"] = true
SR.fc3["F-15C"] = true
SR.fc3["MiG-29A"] = true
SR.fc3["MiG-29S"] = true
SR.fc3["MiG-29G"] = true
SR.fc3["Su-27"] = true
SR.fc3["J-11A"] = true
SR.fc3["Su-33"] = true
SR.fc3["Su-25"] = true
SR.fc3["Su-25T"] = true

function SR.shouldUseUnitDetails(_slot)

    if  _slot == "Tactical-Commander" or _slot == "Game-Master" or _slot == "JTAC-Operator" or _slot == "Observer"  then
        return false
    end
    
    return true
end

-- returns the player's multiplayer slot, and the seat it implies: 0 is the first
function SR.getSlot()

    local _slot = net.get_player_info(net.get_my_player_id(), "slot")

    if not _slot or _slot == '' then
        return "", 0
    end

    _slot = tostring(_slot)

    -- Slot 2744_2 -- backseat slot is Unit ID  _2
    local _seat = tonumber(string.match(_slot, "_(.*)"))

    if _seat and _seat >= 1 then
        return _slot, _seat - 1 -- -1 as seat starts at 2
    end

    return _slot, 0
end

-- The seat the player is in: 0 is the first. The multiplayer slot doesn't change when they move to another seat, and the
-- SEAT cockpit parameter only does in some aircraft (it stays at 0 in the F-14 and SA342), so neither can be relied on.
-- LoGetPlayerSeat isn't documented by ED, so fall back to the slot's seat.
function SR.getSeat(_data, _slotSeat)
    if _data ~= nil and Export.LoGetPlayerSeat then
        local _status, _seat = pcall(Export.LoGetPlayerSeat)

        if _status and type(_seat) == 'number' and _seat >= 0 then
            return _seat
        end
    end

    return _slotSeat
end

-- Runs an aircraft module. If it fails, whatever it had filled in is still sent: otherwise one bad value, such as a
-- display that's off, would stop every radio.
function SR.runAircraftExporter(_aircraftExporter, _update)
    local _status, _result = pcall(_aircraftExporter, _update, SR)

    if _status and type(_result) == 'table' then
        return _result
    end

    SR.errorOnce("Exporter for " .. tostring(_update.unit) .. " failed: " .. (_status and "it returned no data" or SR.debugDump(_result)))

    return _update
end

function SR.exporter()

    local _slotSeat
    SR.lastKnownSlot, _slotSeat = SR.getSlot()

    local _slot = ''

    if SR.lastKnownSlot == nil or SR.lastKnownSlot == '' then
        _slot = 'Spectator'
    else
        if string.find(SR.lastKnownSlot, 'artillery_commander') then
            _slot = "Tactical-Commander"
        elseif string.find(SR.lastKnownSlot, 'instructor') then
            _slot = "Game-Master"
        elseif string.find(SR.lastKnownSlot, 'forward_observer') then
            _slot = "JTAC-Operator" -- "JTAC"
        elseif string.find(SR.lastKnownSlot, 'observer') then
            _slot = "Observer"
        else
            _slot = SR.lastKnownSlot
        end
    end
    
    local _update
    local _data = Export.LoGetSelfData()

    -- REMOVE
   -- SR.log(SR.debugDump(_data).."\n\n")

    if _data ~= nil and not SR.fc3[_data.Name] then
        -- check for death / eject -- call below returns a number when ejected - ignore FC3
        local _device = Export.GetDevice(0)

        if _device == nil or type(_device) == 'number' then
            _data = nil -- wipe out data - aircraft is gone really
        end
    end

    SR.lastKnownSeat = SR.getSeat(_data, _slotSeat)

    if _data ~= nil and SR.shouldUseUnitDetails(_slot) then

        _update = {
            name = "",
            unit = "",
            selected = 1,
            simultaneousTransmissionControl = 0,
            unitId = 0,
            ptt = false,
            capabilities = { dcsPtt = false, dcsIFF = false, dcsRadioSwitch = false, intercomHotMic = false, desc = "" },
            radios = {
                -- Radio 1 is always Intercom
                { name = "", freq = 100, modulation = 3, volume = 1.0, secFreq = 0, freqMin = 1, freqMax = 1, encKey = 0, enc = false, encMode = 0, freqMode = 0, guardFreqMode = 0, volMode = 0, expansion = false, rtMode = 2, model = SR.RadioModels.Intercom },
                { name = "", freq = 0, modulation = 3, volume = 1.0, secFreq = 0, freqMin = 1, freqMax = 1, encKey = 0, enc = false, encMode = 0, freqMode = 0, guardFreqMode = 0, volMode = 0, expansion = false, rtMode = 2 }, -- enc means encrypted
                { name = "", freq = 0, modulation = 3, volume = 1.0, secFreq = 0, freqMin = 1, freqMax = 1, encKey = 0, enc = false, encMode = 0, freqMode = 0, guardFreqMode = 0, volMode = 0, expansion = false, rtMode = 2 },
                { name = "", freq = 0, modulation = 3, volume = 1.0, secFreq = 0, freqMin = 1, freqMax = 1, encKey = 0, enc = false, encMode = 0, freqMode = 0, guardFreqMode = 0, volMode = 0, expansion = false, rtMode = 2 },
                { name = "", freq = 0, modulation = 3, volume = 1.0, secFreq = 0, freqMin = 1, freqMax = 1, encKey = 0, enc = false, encMode = 0, freqMode = 0, guardFreqMode = 0, volMode = 0, expansion = false, rtMode = 2 },
                { name = "", freq = 0, modulation = 3, volume = 1.0, secFreq = 0, freqMin = 1, freqMax = 1, encKey = 0, enc = false, encMode = 0, freqMode = 0, guardFreqMode = 0, volMode = 0, expansion = false, rtMode = 2 },
            },
            control = 0, -- HOTAS
        }
        _update.ambient = {vol = 0.0, abType = '' }
        _update.name = _data.UnitName
        _update.unit = _data.Name
        _update.unitId = Export.LoGetPlayerPlaneId()

        local _latLng,_point = SR.exportPlayerLocation(_data)

        _update.latLng = _latLng
        SR.lastKnownPos = _point

        -- IFF_STATUS:  OFF = 0,  NORMAL = 1 , or IDENT = 2 (IDENT means Blink on LotATC)
        -- M1:-1 = off, any other number on
        -- M2: -1 = OFF, any other number on
        -- M3: -1 = OFF, any other number on
        -- M4: 1 = ON or 0 = OFF
        -- EXPANSION: only enabled if IFF Expansion is enabled
        -- CONTROL: 1 - OVERLAY / SRS, 0 - COCKPIT / Realistic, 2 = DISABLED / NOT FITTED AT ALL
        -- MIC - -1 for OFF or ID of the radio to trigger IDENT Mode if the PTT is used
        -- IFF STATUS{"control":1,"expansion":false,"mode1":51,"mode3":7700,"mode4":true,"status":2,mic=1}

        _update.iff = {status=0,mode1=0,mode2=-1,mode3=0,mode4=false,control=1,expansion=false,mic=-1}

        --   SR.log(_update.unit.."\n\n")

        local aircraftExporter = SR.exporters[_update.unit]

        if aircraftExporter then

          -- show_param_handles_list()
          --  list_cockpit_params()
          --  SR.log(SR.debugDump(getmetatable(GetDevice(1))).."\n\n")

            _update = SR.runAircraftExporter(aircraftExporter, _update)
        else
            -- FC 3
            _update.radios[2].name = "FC3 VHF"
            _update.radios[2].freq = 124.8 * 1000000 --116,00-151,975 MHz
            _update.radios[2].modulation = 0
            _update.radios[2].secFreq = 121.5 * 1000000
            _update.radios[2].volume = 1.0
            _update.radios[2].freqMin = 116 * 1000000
            _update.radios[2].freqMax = 151.975 * 1000000
            _update.radios[2].volMode = 1
            _update.radios[2].freqMode = 1
            _update.radios[2].rtMode = 1

            _update.radios[3].name = "FC3 UHF"
            _update.radios[3].freq = 251.0 * 1000000 --225-399.975 MHZ
            _update.radios[3].modulation = 0
            _update.radios[3].secFreq = 243.0 * 1000000
            _update.radios[3].volume = 1.0
            _update.radios[3].freqMin = 225 * 1000000
            _update.radios[3].freqMax = 399.975 * 1000000
            _update.radios[3].volMode = 1
            _update.radios[3].freqMode = 1
            _update.radios[3].rtMode = 1
            _update.radios[3].encKey = 1
            _update.radios[3].encMode = 1 -- FC3 Gui Toggle + Gui Enc key setting

            _update.radios[4].name = "FC3 FM"
            _update.radios[4].freq = 30.0 * 1000000 --VHF/FM opera entre 30.000 y 76.000 MHz.
            _update.radios[4].modulation = 1
            _update.radios[4].volume = 1.0
            _update.radios[4].freqMin = 30 * 1000000
            _update.radios[4].freqMax = 76 * 1000000
            _update.radios[4].volMode = 1
            _update.radios[4].freqMode = 1
            _update.radios[4].encKey = 1
            _update.radios[4].encMode = 1 -- FC3 Gui Toggle + Gui Enc key setting
            _update.radios[4].rtMode = 1

            _update.radios[5].name = "FC3 HF"
            _update.radios[5].freq = 3.0 * 1000000
            _update.radios[5].modulation = 0
            _update.radios[5].volume = 1.0
            _update.radios[5].freqMin = 1 * 1000000
            _update.radios[5].freqMax = 15 * 1000000
            _update.radios[5].volMode = 1
            _update.radios[5].freqMode = 1
            _update.radios[5].encKey = 1
            _update.radios[5].encMode = 1 -- FC3 Gui Toggle + Gui Enc key setting
            _update.radios[5].rtMode = 1

            _update.control = 0;
            _update.selected = 1
            _update.iff = {status=0,mode1=0,mode2=-1,mode3=0,mode4=false,control=0,expansion=false,mic=-1}

            _update.ambient = {vol = 0.2, abType = 'jet' }
        end

        SR.LastKnownUnitId = _update.unitId
        SR.LastKnownUnitType = _data.Name
    else
        -- There may be a unit but we're purposely ignoring it if you're in a special slot
        
        --Ground Commander or spectator
        _update = {
            name = "Unknown",
            ambient = {vol = 0.0, abType = ''},
            unit = _slot,
            selected = 1,
            ptt = false,
            capabilities = { dcsPtt = false, dcsIFF = false, dcsRadioSwitch = false, intercomHotMic = false, desc = "" },
            simultaneousTransmissionControl = 1,
            latLng = { lat = 0, lng = 0, alt = 0 },
            unitId = 100000001, -- pass through starting unit id here
            radios = {
                --- Radio 0 is always intercom now -- disabled if AWACS panel isnt open
                { name = "SATCOM", freq = 100, modulation = 2, volume = 1.0, secFreq = 0, freqMin = 100, freqMax = 100, encKey = 0, enc = false, encMode = 0, freqMode = 0, volMode = 1, expansion = false, rtMode = 2 },
                { name = "UHF Guard", freq = 251.0 * 1000000, modulation = 0, volume = 1.0, secFreq = 243.0 * 1000000, freqMin = 1 * 1000000, freqMax = 400 * 1000000, encKey = 1, enc = false, encMode = 1, freqMode = 1, volMode = 1, expansion = false, rtMode = 1 },
                { name = "UHF Guard", freq = 251.0 * 1000000, modulation = 0, volume = 1.0, secFreq = 243.0 * 1000000, freqMin = 1 * 1000000, freqMax = 400 * 1000000, encKey = 1, enc = false, encMode = 1, freqMode = 1, volMode = 1, expansion = false, rtMode = 1 },
                { name = "VHF FM", freq = 30.0 * 1000000, modulation = 1, volume = 1.0, secFreq = 1, freqMin = 1 * 1000000, freqMax = 76 * 1000000, encKey = 1, enc = false, encMode = 1, freqMode = 1, volMode = 1, expansion = false, rtMode = 1 },
                { name = "UHF Guard", freq = 251.0 * 1000000, modulation = 0, volume = 1.0, secFreq = 243.0 * 1000000, freqMin = 1 * 1000000, freqMax = 400 * 1000000, encKey = 1, enc = false, encMode = 1, freqMode = 1, volMode = 1, expansion = false, rtMode = 1 },
                { name = "UHF Guard", freq = 251.0 * 1000000, modulation = 0, volume = 1.0, secFreq = 243.0 * 1000000, freqMin = 1 * 1000000, freqMax = 400 * 1000000, encKey = 1, enc = false, encMode = 1, freqMode = 1, volMode = 1, expansion = false, rtMode = 1 },
                { name = "VHF Guard", freq = 124.8 * 1000000, modulation = 0, volume = 1.0, secFreq = 121.5 * 1000000, freqMin = 1 * 1000000, freqMax = 400 * 1000000, encKey = 0, enc = false, encMode = 0, freqMode = 1, volMode = 1, expansion = false, rtMode = 1 },
                { name = "VHF Guard", freq = 124.8 * 1000000, modulation = 0, volume = 1.0, secFreq = 121.5 * 1000000, freqMin = 1 * 1000000, freqMax = 400 * 1000000, encKey = 0, enc = false, encMode = 0, freqMode = 1, volMode = 1, expansion = false, rtMode = 1 },
                { name = "VHF FM", freq = 30.0 * 1000000, modulation = 1, volume = 1.0, secFreq = 1, freqMin = 1 * 1000000, freqMax = 76 * 1000000, encKey = 1, enc = false, encMode = 1, freqMode = 1, volMode = 1, expansion = false, rtMode = 1 },
                { name = "VHF Guard", freq = 124.8 * 1000000, modulation = 0, volume = 1.0, secFreq = 121.5 * 1000000, freqMin = 1 * 1000000, freqMax = 400 * 1000000, encKey = 0, enc = false, encMode = 0, freqMode = 1, volMode = 1, expansion = false, rtMode = 1 },
                { name = "VHF Guard", freq = 124.8 * 1000000, modulation = 0, volume = 1.0, secFreq = 121.5 * 1000000, freqMin = 1 * 1000000, freqMax = 400 * 1000000, encKey = 0, enc = false, encMode = 0, freqMode = 1, volMode = 1, expansion = false, rtMode = 1 },
            },
            radioType = 3,
            iff = {status=0,mode1=0,mode2=-1,mode3=0,mode4=false,control=0,expansion=false,mic=-1}
        }

        -- Allows for custom radio's using the DCS-Plugin scheme.
        local aircraftExporter = SR.exporters[_update.unit]
        if aircraftExporter then
            _update = SR.runAircraftExporter(aircraftExporter, _update)
        end

        -- Use vehicle position if we have one so when you join a vehicle you get LOS etc
        if _data ~= nil then
            local _latLng,_point = SR.exportPlayerLocation(_data)

            _update.latLng = _latLng
            SR.lastKnownPos = _point
        end

        SR.LastKnownUnitId = ""
        SR.LastKnownUnitType = ""
    end

    _update.seat = SR.lastKnownSeat

    if SR.unicast then
        socket.try(SR.UDPSendSocket:sendto(SR.JSON:encode(_update) .. " \n", "127.0.0.1", SR.RADIO_SEND_TO_PORT))
    else
        socket.try(SR.UDPSendSocket:sendto(SR.JSON:encode(_update) .. " \n", "127.255.255.255", SR.RADIO_SEND_TO_PORT))
    end
end


--Coordinates convertion :
--{latitude,longitude}  = LoLoCoordinatesToGeoCoordinates(x,z);

function SR.exportPlayerLocation(_data)

    if _data ~= nil and _data.Position ~= nil then

        local latLng  = Export.LoLoCoordinatesToGeoCoordinates(_data.Position.x,_data.Position.z)
        --LatLng: {"latitude":25.594814853729,"longitude":55.938746498011}

        return { lat = latLng.latitude, lng = latLng.longitude, alt = _data.Position.y },_data.Position
    else
        return { lat = 0, lng = 0, alt = 0 },{ x = 0, y = 0, z = 0 }
    end
end

function SR.exportCameraLocation()
    local _cameraPosition = Export.LoGetCameraPosition()

    if _cameraPosition ~= nil and _cameraPosition.p ~= nil then

        local latLng = Export.LoLoCoordinatesToGeoCoordinates(_cameraPosition.p.x, _cameraPosition.p.z)

        return { lat = latLng.latitude, lng = latLng.longitude, alt = _cameraPosition.p.y },_cameraPosition.p
    end

    return { lat = 0, lng = 0, alt = 0 },{ x = 0, y = 0, z = 0 }
end

-- Mission callbacks

local _running = false
local _nextSend = 0

function SR.onSimulationStart()
    SR.onSimulationStop()

    SR.UDPSendSocket = socket.udp()
    SR.openLOS()

    SR.lastKnownPos = { x = 0, y = 0, z = 0 }
    SR.LastKnownUnitId = ""
    SR.LastKnownUnitType = ""
    SR.clearSpecialOptions()
    SR.clearReportedErrors()

    -- Load the modules again for each mission, because they keep state in local variables
    SR.LoadModsPlugins()

    _nextSend = 0
    _running = true
end

function SR.onSimulationFrame()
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
        _nextSend = _now + SR.SEND_INTERVAL

        _status, _result = pcall(SR.exporter)
        if not _status then
            SR.error('ERROR exporter SRS: ' .. SR.debugDump(_result))
        end
    end
end

function SR.onSimulationStop()
    if not _running then
        return
    end

    _running = false

    SR.UDPSendSocket:close()
    SR.closeLOS()
    SR.closeCockpit()
end

DCS.setUserCallbacks(SR)

SR.log("Loaded SimpleRadio Standalone Export version: VersionPrefix")
