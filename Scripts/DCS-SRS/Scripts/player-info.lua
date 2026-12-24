-- Version VersionPrefix
-- Tells the SRS client the player's name, side, slot and seat. Loaded by main.lua.

local SR = ...

local socket = require("socket")

local PlayerInfo = {}

PlayerInfo.UDPSendSocket = socket.udp()
PlayerInfo.UDPSendSocket:settimeout(0)

local _lastSent = 0;
local _lastSeat = nil

PlayerInfo.onPlayerChangeSlot = function(_id)

    -- send when there are changes
    local _myPlayerId = net.get_my_player_id()

    if _id == _myPlayerId then
        PlayerInfo.sendUpdate(net.get_my_player_id())
    end
  
end

PlayerInfo.onSimulationFrame = function()

    local _now = DCS.getRealTime()

    -- send every 5 seconds, and when the player moves to another seat
    if _now > _lastSent + 5.0 or SR.lastKnownSeat ~= _lastSeat then
        _lastSent = _now
        _lastSeat = SR.lastKnownSeat
        PlayerInfo.sendUpdate(net.get_my_player_id())
    end

end

PlayerInfo.sendUpdate = function(playerID)

	local _update = {
		name = net.get_player_info(playerID, "name"),
		side = net.get_player_info(playerID, "side"),
		seat = SR.lastKnownSeat,
		slot = SR.getSlot(),
	}

	local _jsonUpdate = SR.JSON:encode(_update).." \n"
	socket.try(PlayerInfo.UDPSendSocket:sendto(_jsonUpdate, "127.0.0.1", 5068))
end

DCS.setUserCallbacks(PlayerInfo)
