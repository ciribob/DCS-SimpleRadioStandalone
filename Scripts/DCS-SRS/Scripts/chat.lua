-- Version VersionPrefix
-- Connects to the server's SRS when it's announced in chat, and handles the player's SRSRADIO and SRSTRANS commands.
-- Loaded by main.lua.

local SR = ...

local Chat = {}

Chat.CLIENT_ACCEPT_AUTO_CONNECT = true --- Set to false if you want to disable AUTO CONNECT

function Chat.log(str)
	log.write('SRS-chat', log.INFO, str)
end

function Chat.error(str)
	log.write('SRS-chat', log.ERROR, str)
end

function Chat.debug(str)
	log.write('SRS-chat', log.DEBUG, str)
end

local socket = require("socket")

local srs = nil

pcall(function()
	srs = require("srs")

	Chat.log("Loaded SRS.dll")
end)

if not srs then
	Chat.error("Couldnt load SRS.dll")
end

Chat.UDPSendSocket = socket.udp()
Chat.UDPSendSocket:settimeout(0)

Chat.MESSAGE_PATTERN_OLDER = "This server is running SRS on - ([%w%.%-_:]+)" -- DO NOT MODIFY!!!
Chat.MESSAGE_PATTERN_OLD = "SRS Running @ ([%w%.%-_:]+)"                     -- DO NOT MODIFY!!!
Chat.MESSAGE_PATTERN = "SRS Running on (%d+)"                                            -- DO NOT MODIFY!!!

function Chat.getPortFromMessage(msg)
	return msg:match(Chat.MESSAGE_PATTERN)
end

function Chat.getHostFromMessage(msg)
	local host = msg:match(Chat.MESSAGE_PATTERN_OLD)
	if host ~= nil then return host end

	return msg:match(Chat.MESSAGE_PATTERN_OLDER)
end

-- Register callbacks --

Chat.sendConnect = function(_message)
	socket.try(Chat.UDPSendSocket:sendto(_message.."\n", "127.0.0.1", 5069))
end

Chat.sendCommand = function(_message)

    socket.try(Chat.UDPSendSocket:sendto(SR.JSON:encode(_message).."\n", "127.0.0.1", 9040))
   
end

Chat.findCommandValue = function(key, list)

	for index,str in ipairs(list) do
			
		if str == key then
			
			return list[index+1]
		end
	end
	return nil
end

Chat.handleTransponder = function(msg)

	local transMsg = msg:gsub(':',' ')

	local split = {}
	for token in string.gmatch(transMsg, "[^%s]+") do
	 
	  table.insert(split,token)
	
	end

	local keys =  {"POWER","PWR","M1","M2","M3","M4","IDENT"}

	local commands = {}

	--search for keys
	for _,key in ipairs(keys) do

		local val = Chat.findCommandValue(key, split)

		if val then
			if key == "POWER" or key == "PWR" then
				if val == "ON" then
					table.insert(commands, {Command = 6, Enabled = true})
				elseif val == "OFF" then
					table.insert(commands, {Command = 6, Enabled = false})
				end
			elseif key == "M1" then

				if val == "OFF" then
					table.insert(commands, {Command = 7, Code = -1})
				else
					local code = tonumber(val)

					if code ~= nil then
						table.insert(commands, {Command = 7, Code = code})
					end
				end			
				elseif key == "M2" then
					 if val == "OFF" then
						--Command 13 matches to Enum in the UDPInterfaceCommand Enum
						table.insert(commands, {Command = 13, Code = -1})
					else
						local code = tonumber(val)
	   
						if code ~= nil then
							--Command 13 matches to Enum in the UDPInterfaceCommand Enum
							table.insert(commands, {Command = 13, Code = code})
						end
					end
				
			elseif key == "M3" then
				 if val == "OFF" then
					table.insert(commands, {Command = 8, Code = -1})
				else
					local code = tonumber(val)

					if code ~= nil then
						table.insert(commands, {Command = 8, Code = code})
					end
				end

			elseif key == "M4" then
				if val == "ON" then
					table.insert(commands, {Command = 9, Enabled = true})
				elseif val == "OFF" then
					table.insert(commands, {Command = 9, Enabled = false})
				end
			elseif key == "IDENT" then
				if val == "ON" then
					table.insert(commands, {Command = 10, Enabled = true})
				elseif val == "OFF" then
					table.insert(commands, {Command = 10, Enabled = false})
				end
			end
		end
	end

	return commands

end


Chat.handleRadio = function(msg)

	local transMsg = msg:gsub(':',' ')

	local split = {}
	for token in string.gmatch(transMsg, "[^%s]+") do
	 
	  table.insert(split,token)
	
	end

	local keys =  {"SELECT",
					"RADIO","FREQ","GUARD",
					"FREQUENCY","GRD","FRQ", "VOL","VOLUME","CHANNEL","CHN"}

	local commands = {}

	local radioId = -1

	--search for keys
	for _,key in ipairs(keys) do

		local val = Chat.findCommandValue(key, split)

		if val then
			if key == "SELECT" or key == "RADIO" then

				local code = tonumber(val)
				if code ~= nil then
					radioId  = code
					if key == "SELECT" then
						table.insert(commands, {Command = 1, RadioId = radioId})
					end
				end

			elseif key == "FREQ" or key == "FREQUENCY" or key == "FRQ" then

				if radioId > 0 then
					local frq = tonumber(val)

					if frq ~= nil then
						table.insert(commands, {Command = 12,  RadioId = radioId, Frequency = frq})
					end
				end
			elseif key == "VOL" or key == "VOLUME" then

				if radioId > 0 then
					local vol = tonumber(val)

					if vol ~= nil then

						if vol > 1.0 then
							vol = 1.0
						elseif vol < 0 then
							vol = 0
						end

						table.insert(commands, {Command = 5,  RadioId = radioId, Volume = vol})
					end
				end
			elseif key == "CHN" or key == "CHANNEL" then

				if radioId > 0 then
					if val == "UP" or val == "+" then
						table.insert(commands, {Command = 3,  RadioId = radioId})
					elseif val == "DOWN" or val == "-" then
						table.insert(commands, {Command = 4,  RadioId = radioId})
					end
				end
			elseif key == "GUARD" or key == "GRD" then
				if val == "ON" then
					table.insert(commands, {Command = 11, Enabled = true, RadioId = radioId})
				elseif val == "OFF" then
					table.insert(commands, {Command = 11, Enabled = false, RadioId = radioId})
				end
			end
		end
	end

	if radioId > 0 then
		return commands
	end

	return {}

end

Chat.onChatMessage = function(msg, from)
	-- Only accept auto connect message coming from host.
	if Chat.CLIENT_ACCEPT_AUTO_CONNECT and from == 1 then
		local host = nil
		local port = Chat.getPortFromMessage(msg)
		if port ~= nil then 
			local ip = net.get_server_host()

			-- check if host has port - if it does remove it and re-add the SRS one
			if string.find(ip, ":", 1, true) then
				Chat.log("Got Server Host Automatically with port - will strip " .. ip)
				ip = string.sub(ip, 1, string.find(ip, ":", 1, true) - 1)
			end
			
			host = ip .. ':' .. port
		else
			host = Chat.getHostFromMessage(msg)
		end
		if host == nil then 
			Chat.debug("Error getting host from message: " .. msg)
			return
		end

		Chat.log(string.format("Got SRS Auto Connect message: %s", host))

		local enabled = OptionsData.getPlugin("DCS-SRS", "srsAutoLaunchEnabled")
		if srs and enabled then
			local path = srs.get_srs_path()
			if path ~= "" then
				Chat.log("Trying to Launch SRS @ " .. path)
				srs.start_srs(host)
			end
		end
		Chat.sendConnect(host)
	end

    -- MESSAGE FROM MYSELF
    if from == net.get_my_player_id() then
		
		msg = msg:upper()

		if string.find(msg,"SRSTRANS",1,true) then
			local commands = Chat.handleTransponder(msg) 

			for _,command in pairs(commands) do
				Chat.sendCommand(command)
			end
		elseif string.find(msg,"SRSRADIO",1,true) then
			local commands = Chat.handleRadio(msg) 

			for _,command in pairs(commands) do
				Chat.sendCommand(command)
			end
		end
	end

end


DCS.setUserCallbacks(Chat)
