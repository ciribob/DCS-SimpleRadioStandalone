-- Version VersionPrefix
-- Loads the aircraft modules, and other mods' SRS plugins. Loaded by main.lua.

local SR = ...

-- Fills SR.exporters: the function that exports each aircraft, by the aircraft's name
function SR.LoadModsPlugins()
    SR.exporters = {}

    -- Load SRS Maintained Modules
    local SRSModulesPath = lfs.writedir() .. [[Mods\Services\DCS-SRS\Scripts\modules]]
    for moduleFile in lfs.dir(SRSModulesPath) do
        SR.LoadModule(SRSModulesPath .. [[\]] .. moduleFile)
    end

    -- Check the 3 main Mods sub-folders
    local aircraftModsPath = lfs.writedir() .. [[Mods\Aircraft]]
    SR.ModsPluginsRecursiveSearch(aircraftModsPath)

    local TechModsPath = lfs.writedir() .. [[Mods\Tech]]
    SR.ModsPluginsRecursiveSearch(TechModsPath)

    -- local ServicesModsPath = lfs.writedir() .. [[Mods\Services]]
    -- SR.ModsPluginsRecursiveSearch(ServicesModsPath)
end

-- Performs a search of subfolders for SRS/autoload.lua
-- companion function to SR.LoadModsPlugins()
function SR.ModsPluginsRecursiveSearch(modsPath)
    local mode, errmsg
    mode, errmsg = lfs.attributes (modsPath, "mode")
   
    -- Check that Mod folder actually exists, if not then do nothing
    if mode == nil or mode ~= "directory" then
        SR.error("Can't look for SRS plugins, as this isn't a folder: '" .. modsPath .. "'")
        return
    end

    SR.debug("Searching for mods in '" .. modsPath .. "'")
    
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
        local ok, err = pcall(function()
            assert(loadfile(modulePath))().register(SR)
        end)

        if not ok then
            SR.error("Failed loading SRS Mod plugin '" .. modulePath .. "': " .. tostring(err))
        else
            SR.debug("Loaded SRS Mod plugin '" .. modulePath .. "'")
        end
    end
end
