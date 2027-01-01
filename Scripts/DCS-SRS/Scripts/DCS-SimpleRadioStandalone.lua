-- Version VersionPrefix

-- Special thanks to Cap. Zeen, Tarres and Splash for all the help
-- with getting the radio information :)
-- Run the installer to correctly install this file

-- Sends the aircraft's radios to the SRS client. Loaded by DCS-SRSGameGUI.lua, along with the rest of the GameGUI hook.

local SR = {}

-- Known radio presets (think make and model).
SR.RadioModels = {
    Intercom = "intercom",

    -- WW2
    AN_ARC5 = "arc5",
    FUG_16_ZY = "fug16zy",
    R1155 = "r1155",
    SCR522A = "scr522a",
    T1154 = "t1154",

    -- Western
    AN_ARC27 = "arc27",
    AN_ARC51 = "arc51",
    AN_ARC51BX = "arc51",
    AN_ARC131 = "arc131",
    AN_ARC134 = "arc134",
    AN_ARC164 = "arc164",
    AN_ARC182 = "arc186",
    AN_ARC186 = "arc186",
    AN_ARC201D = "arc201d",
    AN_ARC210 = "arc210",
    AN_ARC220 = "arc220",
    AN_ARC222 = "arc222",
    LINK16 = "link16",
    

    -- Eastern
    Baklan_5 = "baklan5",
    JADRO_1A = "jadro1a",
    R_800 = "r800",
    R_828 = "r828",
    R_832M = "r832m",
    R_852 = "r852",
    R_862 = "r862",
    R_863 = "r863",
    R_864 = "r864",
    RSI_6K = "rsi6k",
}

SR.LOS_RECEIVE_PORT = 9086
SR.LOS_SEND_TO_PORT = 9085
SR.RADIO_SEND_TO_PORT = 9084


SR.LOS_FRAME_BUDGET = 0.001 -- seconds of simulation-frame time to spend on LOS checks

SR.unicast = true --DONT CHANGE THIS

SR.SEND_INTERVAL = 0.2 -- seconds

SR.lastKnownPos = { x = 0, y = 0, z = 0 }
SR.lastKnownSeat = 0
SR.lastKnownSlot = ''

SR.LastKnownUnitId = "" -- used for a10c volume
SR.LastKnownUnitType = ""    -- used for F/A-18C ENT button

SR.MIDS_FREQ = 1030.0 * 1000000 -- Start at UHF 300
SR.MIDS_FREQ_SEPARATION = 1.0 * 100000 -- 0.1 MHZ between MIDS channels

function SR.log(str)
    log.write('SRS-export', log.INFO, str)
end

function SR.error(str)
    log.write('SRS-export', log.ERROR, str)
end

function SR.debug(str)
    log.write('SRS-export', log.DEBUG, str)
end

function SR.trace(str)
    log.write('SRS-export', log.TRACE, str)
end

-- For errors that would otherwise be repeated on every update
local _reportedErrors = {}
function SR.errorOnce(str)
    if not _reportedErrors[str] then
        _reportedErrors[str] = true
        SR.error(str)
    end
end

SR.log("Loading SimpleRadio Standalone Export...")

local socket = require("socket")

local JSON = loadfile("Scripts\\JSON.lua")()
SR.JSON = JSON

-- lua-srs.dll reads the cockpit displays and parameters, because GameGUI's Export table can't
local _cockpitLoaded, cockpit = pcall(require, "srs.cockpit")
if not _cockpitLoaded then
    SR.error("Can't read cockpit displays: " .. tostring(cockpit))
end

local terrain = require('terrain')

if terrain ~= nil then
    SR.debug("Loaded Terrain - SimpleRadio Standalone!")
end

SR.exporters = {}   -- exporter table. Filled when a mission starts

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

--[[ Reading special options.
   option: dot separated 'path' to your option under the plugins field,
   ie 'DCS-SRS.srsAutoLaunchEnabled', or 'SA342.HOT_MIC'
--]]
SR.specialOptions = {}
function SR.getSpecialOption(option)
    if not SR.specialOptions[option] then
        local options = require('optionsEditor')
        -- If the option doesn't exist, a nil value is returned.
        -- Memoize into a subtable to avoid entering that code again,
        -- since options.getOption ends up doing a disk access.
        SR.specialOptions[option] = { value = options.getOption('plugins.'..option) }
    end
    
    return SR.specialOptions[option].value
end

-- Function to load mods' SRS plugin script
function SR.LoadModsPlugins()
    -- Load SRS Maintained Modules
    local SRSModulesPath = lfs.writedir() .. [[Mods\Services\DCS-SRS\Scripts\DCS-SRS-Modules]]
    for moduleFile in lfs.dir(SRSModulesPath) do
        SR.LoadModule(SRSModulesPath .. [[\]] .. moduleFile)
    end

    -- Check the 3 main Mods sub-folders
    local aircraftModsPath = lfs.writedir() .. [[Mods\Aircraft]]
    SR.ModsPuginsRecursiveSearch(aircraftModsPath)

    local TechModsPath = lfs.writedir() .. [[Mods\Tech]]
    SR.ModsPuginsRecursiveSearch(TechModsPath)

    -- local ServicesModsPath = lfs.writedir() .. [[Mods\Services]]
    -- SR.ModsPuginsRecursiveSearch(ServicesModsPath)
end

-- Performs a search of subfolders for SRS/autoload.lua
-- compainion function to SR.LoadModsPlugins()
function SR.ModsPuginsRecursiveSearch(modsPath)
    local mode, errmsg
    mode, errmsg = lfs.attributes (modsPath, "mode")
   
    -- Check that Mod folder actually exists, if not then do nothing
    if mode == nil or mode ~= "directory" then
        SR.error("SR.RecursiveSearch(): modsPath is not a directory or is null: '" .. modsPath)
        return
    end

    SR.debug("Searching for mods in '" .. modsPath)
    
    -- Process each available Mod
    for modFolder in lfs.dir(modsPath) do
        local modAutoloadPath = modsPath .. [[\]] .. modFolder .. [[\SRS\autoload.lua]]

        -- If the Mod declares an SRS autoload file we process it
        SR.LoadModule(modAutoloadPath)
    end
end

function SR.LoadModule(modulePath)
    local mode, errmsg
    mode, errmsg = lfs.attributes(modulePath, "mode")

    if mode ~= nil and mode == "file" then
        -- Try to load the Mod's script through a protected environment to avoid to invalidate SRS entirely if the script contains any error
        local status, error = pcall(function()
            loadfile(modulePath)().register(SR)
        end)

        if error then
            SR.error("Failed loading SRS Mod plugin due to an error in '" .. modulePath .. "'")
        else
            SR.debug("Loaded SRS Mod plugin '" .. modulePath .. "'")
        end
    end
end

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
        _update.ambient = {abType = '' }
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

            _update.ambient = {gainOffsetdB = 2.5, abType = 'jet' }
        end

        SR.LastKnownUnitId = _update.unitId
        SR.LastKnownUnitType = _data.Name
    else
        -- There may be a unit but we're purposely ignoring it if you're in a special slot
        
        --Ground Commander or spectator
        _update = {
            name = "Unknown",
            ambient = {abType = ''},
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


local _losPending = {}
local _losOrder = {}
local _losActive = nil
local _losLastRidges = {}

local LOS_EARTH = 2 * 6378100 * 4 / 3 -- twice the effective Earth radius, 4/3 for atmospheric refraction
local LOS_ANTENNA = 3
local LOS_SEA_SAMPLES = 10

-- Values of the mission-scripting land.SurfaceType enum; the hook terrain module exposes only the query.
local LOS_SEA_WATER = 3
local LOS_SEA_SHALLOW_WATER = 2

local LOS_LEGACY_OFFSET = 20.0
local LOS_LEGACY_OFFSET_MAX = 200.0
local LOS_LEGACY_OFFSET_STEP = 20.0

local RIDGE_LINE_LENGTH = 15000
local RIDGE_SHORTEST = 250
local RIDGE_MARGIN = 5
local RIDGE_GROUND_SAMPLES = 8

local function losPause()
    if coroutine.running() then
        coroutine.yield()
    end
end

local function losTerrainShape()
    if terrain.getTerrainShpare then
        return terrain.getTerrainShpare()
    end
    return "FLAT"
end

local function losNewModelSupported()
    return losTerrainShape() ~= "SPHERE"
end

-- Legacy antenna-raising check, used on round maps that the flat-map maths doesn't fit.
local function losLegacyCheck(request)
    local me = SR.lastKnownPos
    local point = Export.LoGeoCoordinatesToLoCoordinates(request.lng, request.lat)
    local myY, otherY = me.y + LOS_LEGACY_OFFSET, request.alt + LOS_LEGACY_OFFSET

    local function visible(myOffset)
        return terrain.isVisible(me.x, me.y + myOffset, me.z, point.x, request.alt + LOS_LEGACY_OFFSET, point.z)
    end

    if visible(LOS_LEGACY_OFFSET) then
        return { legacy = true, los = 0.0 }
    end

    for offset = LOS_LEGACY_OFFSET + LOS_LEGACY_OFFSET_STEP,
        LOS_LEGACY_OFFSET_MAX - LOS_LEGACY_OFFSET_STEP, LOS_LEGACY_OFFSET_STEP do
        if visible(offset) then
            return { legacy = true, los = offset / LOS_LEGACY_OFFSET_MAX }
        end
    end

    if visible(LOS_LEGACY_OFFSET_MAX) then
        return { legacy = true, los = 0.99 }
    end

    return { legacy = true, los = 1.0 }
end

-- Point-sampling ridge search, used for flat maps.
local function losGroundHeight(x, z)
    local y = terrain.GetHeight(x, z)
    losPause()
    return y
end

local function findRidges(me, other, last)
    local dx, dz = other.x - me.x, other.z - me.z
    local distance = math.sqrt(dx * dx + dz * dz)
    if distance < RIDGE_SHORTEST then return nil end

    local myY, otherY = me.y + LOS_ANTENNA, other.y + LOS_ANTENNA
    local function bulge(s) return s * (distance - s) / LOS_EARTH end
    local function groundAt(s)
        return losGroundHeight(me.x + dx * s / distance, me.z + dz * s / distance)
    end

    -- DCS maps are flat, so one long terrain.isVisible ray would see straight through
    -- the Earth's horizon. Check the segment in short pieces instead, lowering each
    -- piece's endpoints by the curvature bulge at those distances. The raycast then
    -- follows the curved path closely enough, while each piece stays at most
    -- RIDGE_LINE_LENGTH long.
    local function segmentHasLineOfSight(s1, y1, s2, y2)
        local lines = math.ceil((s2 - s1) / RIDGE_LINE_LENGTH)
        local a, ya = s1, y1
        for i = 1, lines do
            local b = s1 + (s2 - s1) * i / lines
            local yb = y1 + (y2 - y1) * i / lines
            local pieceVisible = terrain.isVisible(
                    me.x + dx * a / distance, ya - bulge(a), me.z + dz * a / distance,
                    me.x + dx * b / distance, yb - bulge(b), me.z + dz * b / distance)
            losPause()
            if not pieceVisible then return false end
            a, ya = b, yb
        end
        return true
    end

    if segmentHasLineOfSight(0, myY, distance, otherY) then return nil end

    local mySlope, otherSlope = -math.huge, -math.huge
    local myRidge, theirRidge = 0.5, 0.5
    local function addGround(s)
        local y = groundAt(s) + bulge(s)
        local fromMe, fromOther = (y - myY) / s, (y - otherY) / (distance - s)
        if fromMe > mySlope then mySlope, myRidge = fromMe, s / distance end
        if fromOther > otherSlope then otherSlope, theirRidge = fromOther, s / distance end
    end
    local function limit(s)
        return math.min(myY + mySlope * s, otherY + otherSlope * (distance - s)) + RIDGE_MARGIN
    end

    if last then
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

local function losSeaShareFallback(me, other)
    local sea = 0
    for i = 1, LOS_SEA_SAMPLES do
        local s = (i - 0.5) / LOS_SEA_SAMPLES
        local x, z = me.x + (other.x - me.x) * s, me.z + (other.z - me.z) * s
        local surface = terrain.GetSurfaceType(x, z)
        local water = surface == LOS_SEA_WATER or surface == LOS_SEA_SHALLOW_WATER
        if water and math.abs(terrain.GetHeight(x, z)) < 1 then
            sea = sea + 1
        end
    end
    return sea / LOS_SEA_SAMPLES
end

local function losFallbackResult(ridges, me, other)
    local sea = losSeaShareFallback(me, other)
    if not ridges then
        return { clear = true, sea = sea }
    end

    local dx, dz = other.x - me.x, other.z - me.z
    local distance = math.max(1, math.sqrt(dx * dx + dz * dz))
    return {
        clear = false,
        edge = math.sqrt(2 * ridges.mine * ridges.theirs / distance),
        myHeight = ridges.myHeight,
        otherHeight = ridges.theirHeight,
        sea = sea,
    }
end

local function losSendResult(request, result)
    local payload = { id = request.id, seq = request.seq, legacy = result.legacy or false, clear = result.clear or false }
    if result.legacy then
        payload.los = result.los
    elseif result.clear then
        payload.sea = result.sea
    else
        payload.edge = result.edge
        payload.myHeight = result.myHeight
        payload.otherHeight = result.otherHeight
        payload.sea = result.sea
    end

    local byteData = SR.JSON:encode({ payload }) .. " \n"
    if SR.unicast then
        socket.try(SR.UDPSendSocket:sendto(byteData, "127.0.0.1", SR.LOS_SEND_TO_PORT))
    else
        socket.try(SR.UDPSendSocket:sendto(byteData, "127.255.255.255", SR.LOS_SEND_TO_PORT))
    end
end

local function losDrainRequests()
    while true do
        local received = SR.UDPLosReceiveSocket:receive()
        if not received then return end
        local decoded = SR.JSON:decode(received)
        if decoded then
            for _, request in ipairs(decoded) do
                if request.id and request.seq then
                    if not _losPending[request.id] then
                        _losOrder[#_losOrder + 1] = request.id
                    end
                    _losPending[request.id] = request
                end
            end
        end
    end
end

local function losStartActive(request)
    local point = Export.LoGeoCoordinatesToLoCoordinates(request.lng, request.lat)
    local me = { x = SR.lastKnownPos.x, y = SR.lastKnownPos.y, z = SR.lastKnownPos.z }
    local other = { x = point.x, y = request.alt, z = point.z }

    if not losNewModelSupported() then
        return { request = request, me = me, other = other, legacyResult = losLegacyCheck(request) }
    end

    return {
        request = request,
        me = me,
        other = other,
        usesRidges = true,
        coroutine = coroutine.create(function() return findRidges(me, other, _losLastRidges[request.id]) end),
    }
end

local function losStartNext()
    while #_losOrder > 0 do
        local id = table.remove(_losOrder, 1)
        local request = _losPending[id]
        if request then
            _losPending[id] = nil
            _losActive = losStartActive(request)
            return true
        end
    end
    return false
end

local function losComplete(active, result)
    _losActive = nil
    if active.usesRidges and result and not result.clear then
        _losLastRidges[active.request.id] = {
            myRidge = result.myRidge,
            theirRidge = result.theirRidge,
        }
    end
    losSendResult(active.request, result)
end

function SR.readLOSSocket()
    local frameStart = socket.gettime()
    losDrainRequests()

    if not _losActive and not losStartNext() then return end
    local active = _losActive

    if active.legacyResult then
        losComplete(active, active.legacyResult)
        return
    end

    while active.coroutine and socket.gettime() - frameStart < SR.LOS_FRAME_BUDGET do
        local ok, ridges = coroutine.resume(active.coroutine)
        if not ok then
            SR.error("Error checking LOS: " .. tostring(ridges))
            _losActive = nil
            return
        end

        if coroutine.status(active.coroutine) == "dead" then
            local result = losFallbackResult(ridges, active.me, active.other)
            result.myRidge = ridges and ridges.myRidge or nil
            result.theirRidge = ridges and ridges.theirRidge or nil
            losComplete(active, result)
            return
        end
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

function SR.getRadioVolume(_deviceId, _arg, _minMax, _invert)

    local _device = Export.GetDevice(_deviceId)

    if not _minMax then
        _minMax = { 0.0, 1.0 }
    end

    if _device then
        local _val = tonumber(_device:get_argument_value(_arg))
        local _reRanged = SR.rerange(_val, _minMax, { 0.0, 1.0 })  --re range to give 0.0 - 1.0

        if _invert then
            return SR.round(math.abs(1.0 - _reRanged), 0.005)
        else
            return SR.round(_reRanged, 0.005);
        end
    end
    return 1.0
end

function SR.getKnobPosition(_deviceId, _arg, _minMax, _mapMinMax)

    local _device = Export.GetDevice(_deviceId)

    if _device then
        local _val = tonumber(_device:get_argument_value(_arg))
        local _reRanged = SR.rerange(_val, _minMax, _mapMinMax)

        return _reRanged
    end
    return -1
end

function SR.getSelectorPosition(_args, _step)
    local _value = Export.GetDevice(0):get_argument_value(_args)
    local _num = math.abs(tonumber(string.format("%.0f", (_value) / _step)))

    return _num

end

function SR.getButtonPosition(_args)
    local _value = Export.GetDevice(0):get_argument_value(_args)

    return _value

end

function SR.getNonStandardSpinner(_deviceId, _range, _step, _round)
    local _value = Export.GetDevice(0):get_argument_value(_deviceId)
    -- round to x decimal places
    _value = SR.advRound(_value,_round)

    -- round to nearest step
    -- then round again to X decimal places
    _value = SR.advRound(SR.round(_value, _step),_round)

    --round to the step of the values
    local _res = _range[_value]

    if not _res then
        return 0
    end

    return _res

end

function SR.getAmbientVolumeEngine()

    local _res = 0
    
    pcall(function()
    
        local engine = Export.LoGetEngineInfo()

        --{"EngineStart":{"left":0,"right":0},"FuelConsumption":{"left":1797.9623832703,"right":1795.5901498795},"HydraulicPressure":{"left":0,"right":0},"RPM":{"left":97.268943786621,"right":97.269966125488},"Temperature":{"left":746.81764087677,"right":745.09023532867},"fuel_external":0,"fuel_internal":0.99688786268234}
        --SR.log(JSON:encode(engine))
        if engine.RPM and engine.RPM.left > 1 then
            _res = engine.RPM.left 
        end

        if engine.RPM and engine.RPM.right > 1 then
            _res = engine.RPM.right
        end
    end )

    return SR.round(_res,1)
end


function SR.getRadioFrequency(_deviceId, _roundTo, _ignoreIsOn)
    local _device = Export.GetDevice(_deviceId)

    if not _roundTo then
        _roundTo = 5000
    end

    if _device then
        if _device:is_on() or _ignoreIsOn then
            -- round as the numbers arent exact
            return SR.round(_device:get_frequency(), _roundTo)
        end
    end
    return 1
end


function SR.getRadioModulation(_deviceId)
    local _device = Export.GetDevice(_deviceId)

    local _modulation = 0

    if _device then

        pcall(function()
            _modulation = _device:get_modulation()
        end)

    end
    return _modulation
end

function SR.rerange(_val, _minMax, _limitMinMax)
    return ((_limitMinMax[2] - _limitMinMax[1]) * (_val - _minMax[1]) / (_minMax[2] - _minMax[1])) + _limitMinMax[1];

end

function SR.round(number, step)
    if number == 0 then
        return 0
    else
        return math.floor((number + step / 2) / step) * step
    end
end


function SR.advRound(number, decimals, method)
    if string.find(number, "%p" ) ~= nil then
        decimals = decimals or 0
        local lFactor = 10 ^ decimals
        if (method == "ceil" or method == "floor") then
            -- ceil: Returns the smallest integer larger than or equal to number
            -- floor: Returns the smallest integer smaller than or equal to number
            return math[method](number * lFactor) / lFactor
        else
            return tonumber(("%."..decimals.."f"):format(number))
        end
    else
        return number
    end
end

function SR.nearlyEqual(a, b, diff)
    return math.abs(a - b) < diff
end

-- Reads the cockpit through lua-srs.dll. Returns nil if that fails.
function SR.readCockpit(_function, _argument)
    if not _cockpitLoaded then
        return nil
    end

    local _value, _error = cockpit[_function](_argument)
    if _error then
        SR.errorOnce(_error)
    end

    return _value
end

-- Same as get_param_handle(_name):get() in Export.lua
function SR.getParam(_name)
    return SR.readCockpit("get_param", _name) or 0
end

-- SOURCE: DCS-BIOS! Thank you! https://dcs-bios.readthedocs.io/
-- The function return a table with values of given indicator
-- The value is retrievable via a named index. e.g. TmpReturn.txt_digits
function SR.getListIndicatorValue(IndicatorID)
    local ListIindicator = SR.readCockpit("list_indication", IndicatorID)
    local TmpReturn = {}

    if not ListIindicator or ListIindicator == "" then
        return nil
    end

    local ListindicatorMatch = ListIindicator:gmatch("-----------------------------------------\n([^\n]+)\n([^\n]*)\n")
    while true do
        local Key, Value = ListindicatorMatch()
        if not Key then
            break
        end
        TmpReturn[Key] = Value
    end

    return TmpReturn
end


function SR.basicSerialize(var)
    if var == nil then
        return "\"\""
    else
        if ((type(var) == 'number') or
                (type(var) == 'boolean') or
                (type(var) == 'function') or
                (type(var) == 'table') or
                (type(var) == 'userdata') ) then
            return tostring(var)
        elseif type(var) == 'string' then
            var = string.format('%q', var)
            return var
        end
    end
end

function SR.debugDump(o)
    if o == nil then
        return "~nil~"
    elseif type(o) == 'table' then
        local s = '{ '
        for k,v in pairs(o) do
                if type(k) ~= 'number' then k = '"'..k..'"' end
                s = s .. '['..k..'] = ' .. SR.debugDump(v) .. ','
        end
        return s .. '} '
    else
        return tostring(o)
    end

end


function SR.tableShow(tbl, loc, indent, tableshow_tbls) --based on serialize_slmod, this is a _G serialization
    tableshow_tbls = tableshow_tbls or {} --create table of tables
    loc = loc or ""
    indent = indent or ""
    if type(tbl) == 'table' then --function only works for tables!
        tableshow_tbls[tbl] = loc

        local tbl_str = {}
    
        tbl_str[#tbl_str + 1] = indent .. '{\n'

        for ind,val in pairs(tbl) do -- serialize its fields
            if type(ind) == "number" then
                tbl_str[#tbl_str + 1] = indent
                tbl_str[#tbl_str + 1] = loc .. '['
                tbl_str[#tbl_str + 1] = tostring(ind)
                tbl_str[#tbl_str + 1] = '] = '
            else
                tbl_str[#tbl_str + 1] = indent
                tbl_str[#tbl_str + 1] = loc .. '['
                tbl_str[#tbl_str + 1] = SR.basicSerialize(ind)
                tbl_str[#tbl_str + 1] = '] = '
            end

            if ((type(val) == 'number') or (type(val) == 'boolean')) then
                tbl_str[#tbl_str + 1] = tostring(val)
                tbl_str[#tbl_str + 1] = ',\n'
            elseif type(val) == 'string' then
                tbl_str[#tbl_str + 1] = SR.basicSerialize(val)
                tbl_str[#tbl_str + 1] = ',\n'
            elseif type(val) == 'nil' then -- won't ever happen, right?
                tbl_str[#tbl_str + 1] = 'nil,\n'
            elseif type(val) == 'table' then
                if tableshow_tbls[val] then
                    tbl_str[#tbl_str + 1] = tostring(val) .. ' already defined: ' .. tableshow_tbls[val] .. ',\n'
                else
                    tableshow_tbls[val] = loc ..    '[' .. SR.basicSerialize(ind) .. ']'
                    tbl_str[#tbl_str + 1] = tostring(val) .. ' '
                    tbl_str[#tbl_str + 1] = SR.tableShow(val,  loc .. '[' .. SR.basicSerialize(ind).. ']', indent .. '        ', tableshow_tbls)
                    tbl_str[#tbl_str + 1] = ',\n'
                end
            elseif type(val) == 'function' then
                if debug and debug.getinfo then
                    local fcnname = tostring(val)
                    local info = debug.getinfo(val, "S")
                    if info.what == "C" then
                        tbl_str[#tbl_str + 1] = string.format('%q', fcnname .. ', C function') .. ',\n'
                    else
                        if (string.sub(info.source, 1, 2) == [[./]]) then
                            tbl_str[#tbl_str + 1] = string.format('%q', fcnname .. ', defined in (' .. info.linedefined .. '-' .. info.lastlinedefined .. ')' .. info.source) ..',\n'
                        else
                            tbl_str[#tbl_str + 1] = string.format('%q', fcnname .. ', defined in (' .. info.linedefined .. '-' .. info.lastlinedefined .. ')') ..',\n'
                        end
                    end

                else
                    tbl_str[#tbl_str + 1] = 'a function,\n'
                end
            else
                tbl_str[#tbl_str + 1] = 'unable to serialize value type ' .. SR.basicSerialize(type(val)) .. ' at index ' .. tostring(ind)
            end
        end

        tbl_str[#tbl_str + 1] = indent .. '}'
        return table.concat(tbl_str)
    end
end

-- Mission callbacks

local _running = false
local _nextSend = 0

function SR.onSimulationStart()
    SR.onSimulationStop()

    SR.UDPSendSocket = socket.udp()

    --bind for listening for LOS info
    SR.UDPLosReceiveSocket = socket.udp()
    local _bound, _bindError = SR.UDPLosReceiveSocket:setsockname("*", SR.LOS_RECEIVE_PORT)
    if not _bound then
        SR.error("Can't listen for line of sight requests: " .. tostring(_bindError))
    end
    SR.UDPLosReceiveSocket:settimeout(0) --receive timer was 0001

    SR.lastKnownPos = { x = 0, y = 0, z = 0 }
    SR.LastKnownUnitId = ""
    SR.LastKnownUnitType = ""
    SR.specialOptions = {}
    _reportedErrors = {}

    -- Load the modules again for each mission, because they keep state in local variables
    SR.exporters = {}
    SR.LoadModsPlugins()

    _nextSend = 0
    _losPending = {}
    _losOrder = {}
    _losActive = nil
    _losLastRidges = {}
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
    SR.UDPLosReceiveSocket:close()

    if _cockpitLoaded then
        cockpit.close()
    end
end

DCS.setUserCallbacks(SR)

SR.log("Loaded SimpleRadio Standalone Export version: VersionPrefix")

return SR
