-- Version VersionPrefix
-- The SRS panel inside DCS: connect, see what is connected, choose the profile, the sound devices and the volume, and on
-- a second tab the settings of SRS that matter in the cockpit.
-- Loaded by DCS-SRS-OverlayGameGUI.lua. A key on the "DCS-SRS" page in Options > Controls opens and closes it.
--
-- While the panel is open it asks the SRS client for its state twice a second (DCSControlPanelHandler.cs answers).
-- While it is closed, nothing is sent and nothing is drawn.

local lfs = require("lfs")
local log = require("log")
local socket = require("socket")
local DialogLoader = require("DialogLoader")
local Gui = require("dxgui")
local Input = require("Input")
local ListBoxItem = require("ListBoxItem")
local Skin = require("Skin")
local Tools = require("tools")
local U = require("me_utilities")
local net = require("net")

local DIALOG = lfs.writedir() .. "Mods\\Services\\DCS-SRS\\UI\\DCS-SRS-ControlPanel.dlg"
local CONFIG = lfs.writedir() .. "Config/SRSControlPanel.lua"
local PORT = 9042 -- DCSControlPanelUDP in the client
local POLL_INTERVAL = 0.5 -- seconds
local LISTS_INTERVAL = 5
local ANSWER_TIMEOUT = 2
local CONFIRMATION_TIME = 5
local STARTING_TIME = 20
local ROW_HEIGHT = 38 -- pixels
local VOLUME_STEP = 5 -- %
local EFFECT_STEP = 10

local TEXTS = {
    connect = "Connect",
    disconnect = "Disconnect",
    start = "Start SRS",
    connected = "Connected",
    connecting = "Connecting...",
    disconnected = "Not connected",
    looking = "Looking for SRS...",
    notRunning = "SRS isn't running",
    starting = "Starting SRS...",
    pressStart = "Press Start SRS.\n",
    goToStart = "Start SRS on the Connection tab.\n",
    alreadyRunning = "If it's already running, restart or update it.",
    players = "Players: %d",

    game = "DCS",
    voip = "VoIP",

    tabConnection = "Connection",
    tabSettings = "Settings",

    server = "Server",
    paste = "Paste",
    pasteHint = "Puts the address you copied in the server box",
    profile = "Profile",
    automaticProfiles = " (SRS changes it with the aircraft)",
    microphone = "Microphone",
    speakers = "Speakers",
    onlyDisconnected = " (disconnect to change it)",
    volume = "Volume",
    refreshSound = "Refresh Sound Devices",
    refreshSoundHint = "Finds microphones and speakers that were switched on after SRS was started",
    soundRefreshed = "Sound devices refreshed",
    rescanControllers = "Rescan Controllers",
    rescanControllersHint = "Makes joysticks and other controllers work again after they were disconnected",
    controllersRescanned = "Controllers rescanned. New ones can now be used.",
    thisServer = "This DCS server",

    InvalidAddress = "No server with this address was found. Check it and try again.",
    NoAnswer = "The server didn't answer. Is the address right, and is SRS running there?",
    ConnectionLost = "The connection was lost. If that happens each time, the server may need another version of SRS.",
    Microphone = "This microphone can't be used. The one you had before stays.",
    Speakers = "These speakers can't be used. The ones you had before stay.",
    Failed = "That didn't work. The log of SRS says why.",
    startFailed = "SRS didn't start. Start it from your desktop.",
    startedAlready = "SRS is running, but doesn't answer. Restart or update it.",
    noAddress = "Type the address of the server first.",

    scope = "Saved in profile %s. Those with * count for all profiles.",
    on = "On",
    off = "Off",
    radioEffect = "Dry/Wet Radio Voice Effect",

    -- the same as in the window behind the ? of SRS's own overlay
    capabilities = "Radio Capabilities",
    hotMic = "Intercom Hot Mic",
    iff = "DCS IFF",
    radioSwitch = "DCS Radio Switch Controls",
    ptt = "DCS PTT Controls",
    unknown = "Unknown",
}

-- The switches on the second tab, by their keys in the client (ControlPanelSwitches.cs), with their names on its settings page
local SWITCHES = {
    { key = "RadioSwitchIsPTT", name = "Radio Switch works as Push To Talk (PTT)", hint = "The key that selects a radio in SRS transmits as well" },
    { key = "AlwaysAllowHotasControls", name = "ALWAYS allow SRS Hotkeys", hint = "SRS's radio keys work in every aircraft, also if its cockpit chooses the radio" },
    { key = "AlwaysAllowTransponderOverlay", name = "ALWAYS allow Transponder Overlay Controls", hint = "The transponder can be set in the overlay of SRS, also if the cockpit has one" },
    { key = "AllowDCSPTT", name = "Allow INCOCKPIT DCS Controlled PTT", hint = "The push-to-talk switch in the DCS cockpit transmits in SRS" },
    { key = "DisableExpansionRadios", name = "Disable Expansion Radios", hint = "Only the radios that the aircraft really has" },
    { key = "RadioBackgroundNoiseEffect", name = "Enable Background Radio Effects (UHF/VHF/HF/FM)", hint = "The static on a radio" },
    { key = "AmbientCockpitNoiseEffect", name = "Enable Ambient Cockpit Effects", hint = "The cockpit of the caller in the background" },
    { key = "AmbientCockpitIntercomNoiseEffect", name = "Enable Ambient Intercom Effects", hint = "Cockpit sounds on the intercom too" },
    { key = "ShowTransmitterName", name = "Show Transmitter Name (Requires Server ON too) *", hint = "The name of the caller in the overlays, if the server allows it" },
    { key = "Denoise", name = "Microphone Noise Suppression *", hint = "Takes noise out of your microphone" },
    { key = "IncomingAudioAGC", name = "Transmission Output Automatic Gain Control *", hint = "Makes quiet and loud callers about equally loud" },
    { key = "VOX", name = "Use Voice Detection (VOX) on Intercom Hot Mic *", hint = "An open intercom microphone only sends while you speak" },
}

local Panel = {}

local window, main
local page, settings -- the two tabs
local rows -- what scrolls in the second
local tabbed -- the one of them that was open last
local connection -- the socket, while the panel is open
local state -- the last answer of the client, or nil
local silent = false -- we waited for the client, but it doesn't answer
local lastAnswer, nextPoll, nextLists = 0, 0, 0
local config = {}

local filling = false -- while we change something ourselves, so that it isn't taken for the player
local keyboardLocked = false
local addressTyped = false -- what is in the box is the player's, and not what the client has
local message -- of the panel itself, instead of that of the client
local confirmation -- the message for when the client has answered
local confirmedUntil
local startedAt -- when we started SRS, until it answers
local lastUpdate = 0
local looks = {} -- the look of widgets that change theirs
local listed = {} -- what is in each list
local volumeChanged, effectChanged = 0, 0
local switched = {} -- when the player used a switch
local chosen = {} -- when the player chose something in a list

local function write(level, text)
    log.write("SRS-ControlPanel", level, tostring(text))
end

-- ---- the client ----

local function send(request)
    if connection then
        connection:send(net.lua2json(request))
        nextPoll = os.clock() + POLL_INTERVAL
    end
end

-- with the lists, as they can change because of it
local function command(name, details, confirm)
    local request = details or {}
    request.Command = name
    request.Lists = name ~= "Volume" and name ~= "RadioEffect" -- many at once from a slider
    message, confirmation = nil, confirm
    send(request)
end

local function openConnection()
    connection = socket.udp()
    connection:settimeout(0)
    connection:setpeername("127.0.0.1", PORT)
    lastAnswer = os.clock()
    nextPoll, nextLists = 0, 0
end

local function closeConnection()
    if connection then
        connection:close()
        connection = nil
    end
end

local function startSRS(address)
    local loaded, srs = pcall(require, "srs") -- lua-srs.dll, see DCS-SRSGameGUI.lua
    local started, err = false, "no lua-srs.dll"
    if loaded and type(srs) == "table" then
        started, err = srs.start_srs(address) -- only false if it is running already
    end
    startedAt = started and os.clock() or nil
    message = not started and (err and TEXTS.startFailed or TEXTS.startedAlready) or nil
end

local function isStarting()
    return silent and startedAt and os.clock() - startedAt < STARTING_TIME
end

-- ---- the window ----

local function lockKeyboard()
    if not keyboardLocked then
        DCS.lockKeyboardInput(Input.getDeviceKeys(Input.getKeyboardDeviceName()))
        keyboardLocked = true
    end
end

local function unlockKeyboard()
    if keyboardLocked then
        DCS.unlockKeyboardInput(true)
        keyboardLocked = false
    end
end

-- Or the address box would still have the keys when the panel is opened again
local function leaveAddress()
    page.eServer:setFocused(false)
    unlockKeyboard()
end

local function fill(change)
    filling = true
    local ok, err = pcall(change)
    filling = false
    if not ok then
        error(err, 0)
    end
end

-- An error in DCS's event handling would show up every time, so it is only written down
local function handler(action)
    return function(...)
        if filling then
            return
        end
        local ok, err = pcall(action, ...)
        if not ok then
            write(log.ERROR, err)
        end
    end
end

local function setAddress(address)
    fill(function()
        page.eServer:setText(address)
    end)
end

local itemSkin
local function newItem(text)
    if not itemSkin then
        itemSkin = Skin.listBoxItemSkin()
        for _, looks in pairs(itemSkin.skinData.states) do
            for _, look in pairs(looks) do
                if look.text then
                    look.text.fontSize = 16
                    look.text.color = "0xffffffff"
                end
            end
        end
    end
    local item = ListBoxItem.new(text)
    item:setSkin(itemSkin)
    return item
end

-- `entries` have a text and a value. Only touched if something is different, and never while it is open.
local function showList(list, name, entries, selected)
    if list:getWindowVisible() then
        return
    end

    local texts = {}
    for i, entry in ipairs(entries) do
        texts[i] = entry.text
    end
    local content = table.concat(texts, "\n")
    local changed = listed[name] ~= content

    fill(function()
        if changed then
            list:clear()
            for _, entry in ipairs(entries) do
                local item = newItem(entry.text)
                item.value = entry.value
                list:insertItem(item)
            end
            listed[name] = content
        end

        -- the client needs a moment to follow a choice
        local follow = os.clock() - (chosen[name] or 0) > 1
        if changed or follow and listed[name .. " selected"] ~= selected then
            list:selectItem(selected and selected >= 0 and selected < list:getItemCount() and list:getItem(selected) or nil)
            listed[name .. " selected"] = selected
        end
    end)
end

local function texts(names)
    local entries = {}
    for i, name in ipairs(names or {}) do
        entries[i] = { text = name, value = i - 1 }
    end
    return entries
end

local function indexOf(names, wanted)
    for i, name in ipairs(names or {}) do
        if name == wanted then
            return i - 1
        end
    end
end

local function servers()
    local entries = {}
    if state.OfferedAddress and state.OfferedAddress ~= "" then
        table.insert(entries, { text = TEXTS.thisServer .. ": " .. state.OfferedAddress, value = state.OfferedAddress })
    end
    for _, server in ipairs(state.Servers or {}) do
        table.insert(entries, { text = server.Name, value = server.Address })
    end
    return entries
end

-- Gives a widget the look of one of those in pNoVisible
local function dress(widget, look)
    if looks[widget] ~= look then
        widget:setSkin(window.pNoVisible[look]:getSkin())
        looks[widget] = look
    end
end

-- The same as the window behind the ? of SRS's own overlay
local function showHelp()
    local help, controls = main.pHelp, state and state.Controls or {}
    help.sHotMic:setText(controls.HotMic or TEXTS.unknown)
    help.sIFF:setText(controls.IFF or TEXTS.unknown)
    help.sRadioSwitch:setText(controls.RadioSwitch or TEXTS.unknown)
    help.sPTT:setText(controls.PTT or TEXTS.unknown)
    help.sDescription:setText(controls.Description or "")
end

local function showSettings()
    settings.sScope:setText(state and string.format(TEXTS.scope, state.Profile) or "")
    local values = state and state.Switches or {}
    for _, setting in ipairs(SWITCHES) do
        local name = setting.key
        local switch = rows["tb" .. name]
        switch:setEnabled(values[name] ~= nil)
        rows["b" .. name]:setEnabled(values[name] ~= nil)
        -- the client needs a moment to follow
        if os.clock() - (switched[name] or 0) > 1 then
            fill(function()
                switch:setState(values[name] == true)
            end)
        end
        switch:setText(switch:getState() and TEXTS.on or TEXTS.off)
    end

    for _, name in ipairs({ "bEffectDown", "bEffectUp", "hsEffect" }) do
        rows[name]:setEnabled(state ~= nil)
    end
    if state and os.clock() - effectChanged > 1 then
        fill(function()
            rows.hsEffect:setValue(math.floor(state.RadioEffect * 100 + 0.5))
        end)
    end
    rows.sEffect:setText(string.format("%d%%", rows.hsEffect:getValue()))
end

local function showMessage()
    local notRunning = (page:getVisible() and TEXTS.pressStart or TEXTS.goToStart) .. TEXTS.alreadyRunning
    main.sMessage:setText(message or silent and not isStarting() and notRunning or state and TEXTS[state.Problem] or "")
end

local function show()
    local status = state and state.Connection or nil
    local idle = status ~= "Connected" and status ~= "Connecting"

    dress(
        main.sDot,
        status == "Connected" and "sOn" or (status == "Connecting" or isStarting()) and "sWaiting" or silent and "sBad" or "sOff"
    )
    main.sStatus:setText(
        status == "Connected" and TEXTS.connected
            or status == "Connecting" and TEXTS.connecting
            or state and TEXTS.disconnected
            or isStarting() and TEXTS.starting
            or silent and TEXTS.notRunning
            or TEXTS.looking
    )
    main.sPlayers:setText(status == "Connected" and string.format(TEXTS.players, state.Players) or "")

    dress(main.sDotServer, status == "Connected" and "sOn" or "sOff")
    dress(main.sDotGame, state and state.Game and "sOn" or "sOff")
    dress(main.sDotVoIP, state and state.VoIP and "sOn" or "sOff")
    dress(main.sDotLotATC, state and state.LotATC and "sOn" or "sOff")

    page.bConnect:setText(silent and TEXTS.start or idle and TEXTS.connect or TEXTS.disconnect)
    page.bConnect:setEnabled(state ~= nil or silent and not isStarting())
    dress(page.bConnect, idle and "bGo" or "bEnd")

    -- as in the client, the address can only be changed while it isn't connected
    if not idle and page.eServer:getFocused() then
        leaveAddress()
    end
    page.eServer:setEnabled(idle)
    page.clServers:setEnabled(idle and state ~= nil)
    page.bPaste:setEnabled(idle)
    for _, name in ipairs({ "clProfile", "bVolumeDown", "bVolumeUp", "hsVolume" }) do
        page[name]:setEnabled(state ~= nil)
    end
    page.sProfileLabel:setText(TEXTS.profile .. (state and state.AutomaticProfiles and TEXTS.automaticProfiles or ""))

    -- nor can the devices
    local devicesEnabled = state ~= nil and state.DevicesEnabled
    page.bRescanControllers:setEnabled(state ~= nil)
    for _, name in ipairs({ "clMicrophone", "clSpeakers", "bRefreshSound" }) do
        page[name]:setEnabled(devicesEnabled)
    end
    local hint = state and not devicesEnabled and TEXTS.onlyDisconnected or ""
    page.sMicrophoneLabel:setText(TEXTS.microphone .. hint)
    page.sSpeakersLabel:setText(TEXTS.speakers .. hint)

    showMessage()
    showHelp()
    showSettings()
    if not state then
        return
    end

    main.sLotATC:setText(state.LotATCName)
    if page.eServer:getText() == state.Address then
        addressTyped = false
    elseif not addressTyped and not page.eServer:getFocused() then
        setAddress(state.Address)
    end
    config.address = state.Address

    if os.clock() - volumeChanged > 1 then
        fill(function()
            page.hsVolume:setValue(math.floor(state.Volume * 100 + 0.5))
        end)
    end
    page.sVolume:setText(state.VolumeText)

    if state.MicrophoneList then
        local entries, current = servers(), nil
        for i, entry in ipairs(entries) do
            if not current and entry.value == page.eServer:getText() then
                current = i - 1
            end
        end
        showList(page.clServers, "servers", entries, current)
        showList(page.clProfile, "Profile", texts(state.ProfileList), indexOf(state.ProfileList, state.Profile))
        showList(page.clMicrophone, "Microphone", texts(state.MicrophoneList), state.Microphone)
        showList(page.clSpeakers, "Speakers", texts(state.SpeakersList), state.Speakers)
    end
end

-- ---- what the player does ----

local function connect()
    page.eServer:setFocused(false)
    local address = page.eServer:getText():gsub("%s", "")
    if address == "" and state then
        message = TEXTS.noAddress
        return show()
    end

    if state then
        command("Connect", { Address = address })
    else
        config.address = address
        startSRS(address)
        show()
    end
end

local function setVolume(percent)
    volumeChanged = os.clock()
    percent = math.max(0, math.min(100, percent))
    fill(function()
        page.hsVolume:setValue(percent)
    end)
    command("Volume", { Value = percent / 100 })
end

local function setEffect(percent)
    effectChanged = os.clock()
    percent = math.max(0, math.min(100, percent))
    fill(function()
        rows.hsEffect:setValue(percent)
    end)
    command("RadioEffect", { Value = percent / 100 })
end

local function choose(name)
    return handler(function(_, item)
        if item then
            chosen[name] = os.clock()
            listed[name .. " selected"] = nil -- the client may keep the one before
            command(name, { Index = item.value, Name = item:getText() })
            nextLists = os.clock() + 1.1 -- to show what became of it
        end
    end)
end

-- Any of the two tabs, or the help in their place. Neither tab is on then, so a click on any of them closes the help.
local function showPage(shown)
    if shown ~= main.pHelp then
        tabbed = shown
    end
    fill(function()
        main.pTabs.tabConnection:setState(shown == page)
        main.pTabs.tabSettings:setState(shown == settings)
    end)
    for _, each in ipairs({ page, settings, main.pHelp }) do
        each:setVisible(each == shown)
    end
    showMessage()
    if shown ~= page then
        leaveAddress()
    end
end

local savedConfig
local function saveConfig()
    config.x, config.y = window:getPosition()
    local now = table.concat({ config.x, config.y, config.address or "" }, " ")
    if now ~= savedConfig then
        U.saveInFile(config, "config", CONFIG)
        savedConfig = now
    end
end

-- In the middle the first time, and never where it can't be seen, which is hard to find out in VR
local function place()
    local screenWidth, screenHeight = Gui.GetWindowSize()
    local width, height = window:getSize()
    local x = config.x or (screenWidth - width) / 2
    local y = config.y or (screenHeight - height) / 2
    window:setPosition(
        math.floor(math.max(0, math.min(x, screenWidth - width))),
        math.floor(math.max(0, math.min(y, screenHeight - height)))
    )
end

-- Unlike other widgets, a copy doesn't call its onChange by itself
local function copyOf(widget)
    local copy = widget:clone()
    copy:addChangeCallback(function()
        copy:onChange()
    end)
    return copy
end

-- The file of the window has one row, as all of them look the same
local function createRows()
    for i, setting in ipairs(SWITCHES) do
        local label, switch = rows.bRow, rows.tbRow
        if i > 1 then
            local x, y = switch:getPosition()
            label, switch = copyOf(label), copyOf(switch)
            label:setPosition(0, (i - 1) * ROW_HEIGHT)
            switch:setPosition(x, y + (i - 1) * ROW_HEIGHT)
            rows:insertWidget(label)
            rows:insertWidget(switch)
        end
        rows["b" .. setting.key], rows["tb" .. setting.key] = label, switch
    end
    rows:updateWidgetsBounds()
end

local function createWindow()
    local saved = Tools.safeDoFile(CONFIG, false)
    config = saved and saved.config or {}

    window = DialogLoader.spawnDialogFromFile(DIALOG, TEXTS)
    main = window.pMain
    page, settings = main.pConnection, main.pSettings
    rows = settings.spList
    listed = {}
    setAddress(config.address or "")

    page.bConnect.onChange = handler(function()
        if state and state.Connection ~= "Disconnected" then
            command("Disconnect")
        else
            connect()
        end
    end)
    page.clServers.onChange = handler(function(_, item)
        if item then
            setAddress(item.value)
            addressTyped = true
        end
    end)
    page.bPaste.onChange = handler(function()
        local text = require("dxguiWin").GetTextFromClipboard()
        text = text and text:gsub("%s", "") or ""
        if text ~= "" then
            setAddress(text:sub(1, 255))
            addressTyped = true
        end
    end)

    page.eServer.onChange = handler(function()
        addressTyped = true
        message = nil
        showMessage()
    end)
    page.eServer.onFocus = handler(function(_, focused)
        if focused then
            lockKeyboard()
        else
            unlockKeyboard()
        end
    end)
    page.eServer.onKeyDown = handler(function(self, key)
        if key == "return" then
            connect()
        elseif key == "escape" then
            addressTyped = false
            self:setFocused(false)
        end
    end)

    page.clProfile.onChange = choose("Profile")
    page.clMicrophone.onChange = choose("Microphone")
    page.clSpeakers.onChange = choose("Speakers")
    page.bRefreshSound.onChange = handler(function()
        command("RefreshSoundDevices", nil, TEXTS.soundRefreshed)
    end)
    page.bRescanControllers.onChange = handler(function()
        command("RescanControllers", nil, TEXTS.controllersRescanned)
    end)
    page.hsVolume.onChange = handler(function(self)
        setVolume(self:getValue())
    end)
    page.bVolumeDown.onChange = handler(function()
        setVolume(page.hsVolume:getValue() - VOLUME_STEP)
    end)
    page.bVolumeUp.onChange = handler(function()
        setVolume(page.hsVolume:getValue() + VOLUME_STEP)
    end)
    main.bHelp.onChange = handler(function()
        if main.pHelp:getVisible() then
            showPage(tabbed)
        else
            showPage(main.pHelp)
        end
    end)

    createRows()
    for _, setting in ipairs(SWITCHES) do
        local name = setting.key
        local switch = rows["tb" .. name]
        local label = rows["b" .. name]
        label:setText(setting.name)
        label:setTooltipText(setting.hint)
        switch:setTooltipText(setting.hint)
        switch.onChange = handler(function()
            switched[name] = os.clock()
            command("Switch", { Name = name, On = switch:getState() })
            switch:setText(switch:getState() and TEXTS.on or TEXTS.off)
        end)
        -- the whole row works
        label.onChange = handler(function()
            fill(function()
                switch:setState(not switch:getState())
            end)
            switch:onChange()
        end)
    end
    rows.hsEffect.onChange = handler(function(self)
        setEffect(self:getValue())
    end)
    rows.bEffectDown.onChange = handler(function()
        setEffect(rows.hsEffect:getValue() - EFFECT_STEP)
    end)
    rows.bEffectUp.onChange = handler(function()
        setEffect(rows.hsEffect:getValue() + EFFECT_STEP)
    end)

    for tab, its in pairs({ tabConnection = page, tabSettings = settings }) do
        main.pTabs[tab].onShow = handler(function()
            showPage(its)
        end)
    end

    window.onClose = Panel.close -- the x
end

-- ---- for DCS-SRS-OverlayGameGUI.lua ----

function Panel.open()
    if not window then
        createWindow()
    end
    state, silent, message, addressTyped = nil, false, nil, false
    openConnection()
    place()
    show()
    showPage(tabbed or page)
    window:setVisible(true)
    command("RefreshSoundDevices")
end

function Panel.close()
    unlockKeyboard() -- whatever goes wrong after it
    closeConnection()
    if window then
        leaveAddress()
        window:setVisible(false)
        saveConfig()
    end
end

function Panel.toggle()
    local ok, err = pcall(connection and Panel.close or Panel.open)
    if not ok then
        write(log.ERROR, err)
        unlockKeyboard()
        closeConnection()
    end
end

local function update()
    local now = os.clock()
    if now - lastUpdate > 1 then
        lastAnswer = math.max(lastAnswer, now - 1) -- DCS was busy, not SRS
    end
    lastUpdate = now

    local received
    for _ = 1, 10 do -- the latest is enough
        local answer = connection:receive()
        if not answer then
            break
        end
        received = answer
    end

    if received then
        local before = state
        state, silent = net.json2lua(received), false
        lastAnswer = now
        if not before then
            message, startedAt, nextLists = nil, nil, 0
        elseif before.Profile ~= state.Profile then
            nextLists = 0
        end

        if confirmation and state.Problem == "Failed" then
            confirmation = nil
        elseif confirmation then
            message, confirmation, confirmedUntil = confirmation, nil, now + CONFIRMATION_TIME
        elseif confirmedUntil and now > confirmedUntil then
            message, confirmedUntil = nil, nil
        end
        show()
    elseif not silent and now - lastAnswer > ANSWER_TIMEOUT then
        state, silent = nil, true
        show()
    elseif startedAt and now - startedAt > STARTING_TIME then
        startedAt = nil
        show()
    end

    if now >= nextPoll then
        local lists = now >= nextLists
        if lists then
            nextLists = now + LISTS_INTERVAL
            saveConfig() -- also for when DCS is closed with the panel open
        end
        send({ Command = "Status", Lists = lists })
    end
end

-- Costs nothing while the panel is closed
function Panel.frame()
    if not connection then
        return
    end

    local ok, err = pcall(update)
    if not ok then
        write(log.ERROR, err)
        Panel.toggle() -- or it would happen again with each frame
    end
end

return Panel
