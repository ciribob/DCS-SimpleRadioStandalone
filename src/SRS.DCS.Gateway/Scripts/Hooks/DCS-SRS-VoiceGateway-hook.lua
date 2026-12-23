-- DCS-SRS Voice Gateway: dedicated-server hook
--
-- Install: <Saved Games>\<DCS server profile>\Scripts\Hooks\DCS-SRS-VoiceGateway-hook.lua
-- Needs the gateway's webrtc_plugin.dll shim in the server's bin-mt (see README).
--
-- On a player-hosted server, DCS's GameGUI.lua makes the host a voice-chat peer. A dedicated
-- server never loads that code, so this hook does the same job in the server's GUI state:
--   * installs a stand-in for GameGUI's updateVoicechat (VoiceChat.dll reports its RTC and
--     peer-state events through it);
--   * registers the server with VoiceChat first (making it the "GUI-server"), then every player,
--     then starts the voice stream; and re-does this after every mission load.
-- The shim then lets the server's VoiceChat take part and hands each player's radio voice to
-- the SRS gateway. This script itself never touches audio.

local base = _G

local VG = { started = false, lastTry = 0 }

local dcslog = base.require('log')
local function log(s) dcslog.write('SRS-VoiceGateway', dcslog.INFO, s) end

-- Runs a chunk in the GUI state, where VoiceChat lives. Returns its result as a string.
local function inGui(code)
    local ok, r = base.net.dostring_in('gui', code)
    return base.tostring(ok) .. ' ' .. base.tostring(r)
end

local DISPATCHER = [==[
local vc = package.loaded['VoiceChat']
if not vc then return 'no VoiceChat' end
SRS_VG_DISPATCHER = true
function updateVoicechat(t, a1, a2, a3, a4)
  if t == nil or t == 0 then
    if a1 == 1 then vc.reconnect(a2) end
  elseif t == 6 then
    if a1 == 0 then vc.onRtcSignalingChange(a2, a3)
    elseif a1 == 1 then vc.onRtcConnectionChange(a2, a3)
    elseif a1 == 2 then vc.onRtcFailure(a2, a3) end
  elseif t == 7 then
    vc.onProcessState(a1, a2, a3, a4)
  end
end
return 'dispatcher installed'
]==]

local PEER_CONNECT = [[
local vc = package.loaded['VoiceChat']
if not vc then return 'no VoiceChat' end
local id = %d
local pi = net.get_player_info(id)
if not pi then return 'no player info for ' .. id end
local ss = net.get_server_settings()
local ok, e = pcall(vc.onPeerConnect, {
  server_allow_voice_chat   = ss.advanced.voice_chat_server,
  server_allow_extra_radios = ss.advanced.allow_dynamic_radio,
  server_peer_id = net.get_server_id(),
  is_local  = (id == net.get_my_player_id()),
  peer_id = id, peer_name = pi.name, peer_side = pi.side, mic_state = 2 })
return 'onPeerConnect ' .. id .. ' ' .. tostring(ok) .. ' ' .. tostring(e)
]]

local function peerConnect(id)
    log(inGui(base.string.format(PEER_CONNECT, base.tonumber(id))))
end

-- Only on a dedicated server: a player-hosted server already has GameGUI's updateVoicechat.
local function isDedicatedServer()
    if not (base.DCS.isServer() and base.DCS.isMultiplayer()) or base.DCS.isTrackPlaying() then return false end
    local _, r = base.net.dostring_in('gui', "return tostring(updateVoicechat == nil or SRS_VG_DISPATCHER == true)")
    return r == 'true'
end

local function start()
    if VG.started or not isDedicatedServer() then return end
    log(inGui(DISPATCHER))
    local me = base.net.get_my_player_id()
    peerConnect(me) -- the server itself first: local + server id
    for _, id in base.ipairs(base.net.get_player_list() or {}) do
        if id ~= me then peerConnect(id) end
    end
    log("startStream " .. inGui("local ok, e = pcall(package.loaded['VoiceChat'].startStream) return tostring(ok) .. ' ' .. tostring(e)"))
    VG.started = true
end

local cb = {}

function cb.onMissionLoadEnd() base.pcall(start) end

function cb.onMissionLoadBegin()
    if not VG.started then return end
    log("stopStream " .. inGui("local ok = pcall(package.loaded['VoiceChat'].stopStream, false) return tostring(ok)"))
    VG.started = false -- start again once the new mission is up
end

function cb.onSimulationStop() VG.started = false end

function cb.onPlayerConnect(id)
    if VG.started then base.pcall(peerConnect, id) end
end

function cb.onPlayerDisconnect(id)
    if VG.started then
        log(inGui("local ok = pcall(package.loaded['VoiceChat'].onPeerDisconnect, " .. base.tonumber(id) .. ") return tostring(ok)"))
    end
end

function cb.onSimulationFrame()
    if VG.started then return end
    local now = base.DCS.getRealTime()
    if now - VG.lastTry < 1.0 then return end -- retry once a second until the mission is running
    VG.lastTry = now
    local ok, err = base.pcall(start)
    if not ok then log("start failed: " .. base.tostring(err)) end
end

base.DCS.setUserCallbacks(cb)
log("loaded")
