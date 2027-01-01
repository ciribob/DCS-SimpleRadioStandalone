-- Version VersionPrefix
-- The "DCS-SRS" page in DCS's Options > Controls: runs an action when the player presses one of its bindings.
-- Loaded by DCS-SRS-OverlayGameGUI.lua, which provides the actions.
--
-- entry.lua's InputProfiles adds the page, and DCS-SRS\Input\{keyboard,joystick}\default.lua list its commands.
-- DCS doesn't tell Lua when those commands fire. So we read the player's bindings, build an input layer from them,
-- add it to DCS's layer stack and check each frame, in the main menu as well, which commands were pressed.
-- Building the layer mirrors createInputLayer in DCS's Scripts\Input\Loader.lua.

local lfs = require('lfs')
local log = require('log')

-- Our command numbers, as given in the default.lua files, and the action each one runs.
-- We made the numbers up. They're negative so that they can't be the same as one of DCS's own commands.
local COMMANDS = {
    [-9101] = "cycle",
    [-9102] = "toggleVisible",
    [-9103] = "full",
    [-9104] = "minimum",
    [-9105] = "minimumWithVolume",
    [-9106] = "txrxOnly",
    [-9107] = "controlPanel",
}

local PROFILE = 'DCS-SRS' -- also the name of our input layer
local PROFILE_FOLDER = lfs.writedir() .. 'Mods/Services/DCS-SRS/Input'
local CONTROLS_MENU_LAYER = 'InputOptionsView' -- in the stack while the player is in Options > Controls
local RETRY_INTERVAL = 10
local STACK_CHECK_INTERVAL = 1

local Controls = {
    actions = {}, -- by the names in COMMANDS
}

local Input, InputData, InputProfiles, InputUtils
local unavailable = false
local inputDataReady = false

local layerBuilt = false
local menuOpen = false
local nextBuild = 0
local nextStackCheck = 0

local function logError(str)
    log.write('SRS-Controls', log.ERROR, str)
end

local function loadInputModules()
    local ok, err = pcall(function()
        InputData     = require('Input.Data')
        InputProfiles = require('Input.ProfileDatabase')
        InputUtils    = require('Input.Utils')
        Input         = require('Input')
    end)
    if not ok then
        unavailable = true
        logError("DCS Controls bindings unavailable: " .. tostring(err))
    end

    -- the default.lua files call _() to translate, which this Lua state may not have
    if _G._ == nil then
        _G._ = function(s) return s end
    end
end

local function loadProfile()
    if InputData.getProfileUnitName and InputData.getProfileUnitName(PROFILE) then
        -- drop DCS's copy so that the player's saved bindings are read again
        InputData.unloadProfile(PROFILE)
        return
    end

    if not inputDataReady then
        InputData.initialize(lfs.writedir() .. 'Config/Input/', './Config/Input/')
        inputDataReady = true
    end
    InputData.createProfile(InputProfiles.createProfileInfo(PROFILE, PROFILE_FOLDER))
end

-- "Reformers" are DCS's name for modifier keys
local function getReformers(names, modifiers)
    if not names then
        return nil
    end

    local reformers = {}
    for _, name in ipairs(names) do
        local modifier = modifiers[name]
        if modifier then
            table.insert(reformers, { key = modifier.event, deviceId = modifier.deviceId })
        end
    end
    return reformers
end

local function buildLayer()
    loadProfile()

    local commands = InputData.getProfileKeyCommands(PROFILE) or {}
    local modifiers = InputData.getProfileModifiers(PROFILE) or {}

    Input.deleteLayer(PROFILE)
    Input.createLayer(PROFILE)

    for _, modifier in pairs(modifiers) do
        Input.addReformer(PROFILE, modifier.event, modifier.deviceId, modifier.switch)
    end

    for _, command in ipairs(commands) do
        -- DCS can add some of its own shared commands to the profile: skip those
        if COMMANDS[command.down] then
            for deviceName, combos in pairs(command.combos or {}) do
                local deviceId = Input.getDeviceId(deviceName)
                for _, combo in ipairs(combos) do
                    if combo.valid then
                        Input.addKeyCombo(PROFILE,
                            InputUtils.getInputEvent(combo.key), deviceId,
                            getReformers(combo.reformers, modifiers),
                            command.down, command.pressed, command.up, command.cockpit_device_id,
                            command.value_down, command.value_pressed, command.value_up)
                    end
                end
            end
        end
    end

    layerBuilt = true
    nextStackCheck = 0
end

-- Adds our layer to DCS's stack if it isn't there, as DCS drops it when it rebuilds the stack.
-- The stack is left alone while the Controls menu is open.
local function updateStack()
    local stack = Input.getLayerStack() or {}
    local present = false
    menuOpen = false
    for _, layer in ipairs(stack) do
        present = present or layer == PROFILE
        menuOpen = menuOpen or layer == CONTROLS_MENU_LAYER
    end

    if not present and not menuOpen then
        table.insert(stack, PROFILE)
        Input.setLayerStack(stack)
    end
end

local function runPressedActions()
    -- includes DCS's own commands
    for _, input in ipairs(Input.getInputActions() or {}) do
        local action = Controls.actions[COMMANDS[input.action]]
        if action then
            action()
        end
    end
end

-- Builds the layer again on the next frame, from the player's latest bindings
function Controls.rebuild()
    layerBuilt = false
    nextBuild = 0
end

-- Takes our layer out of DCS's stack. The next frame builds it again.
function Controls.remove()
    if layerBuilt then
        pcall(function()
            local stack = {}
            for _, layer in ipairs(Input.getLayerStack() or {}) do
                if layer ~= PROFILE then
                    table.insert(stack, layer)
                end
            end
            Input.setLayerStack(stack)
            Input.deleteLayer(PROFILE)
        end)
    end
    Controls.rebuild()
end

function Controls.frame()
    if not Input and not unavailable then
        loadInputModules()
    end
    if unavailable then
        return
    end

    local now = os.clock()

    if not layerBuilt then
        if now < nextBuild then
            return
        end

        local ok, err = pcall(buildLayer)
        if not ok then
            nextBuild = now + RETRY_INTERVAL
            logError("Couldn't read the DCS Controls bindings: " .. tostring(err))
            return
        end
    end

    if now >= nextStackCheck then
        nextStackCheck = now + STACK_CHECK_INTERVAL

        local menuWasOpen = menuOpen
        local ok, err = pcall(updateStack)
        if not ok then
            Controls.rebuild()
            nextBuild = now + RETRY_INTERVAL
            logError("Couldn't add the DCS Controls bindings: " .. tostring(err))
            return
        end

        if menuWasOpen and not menuOpen then
            Controls.rebuild() -- the player may have changed the bindings
            return
        end
    end

    if not menuOpen then
        runPressedActions()
    end
end

return Controls
