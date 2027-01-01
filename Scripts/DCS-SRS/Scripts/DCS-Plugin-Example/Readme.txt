Assuming the Mod is named "MyModName", copy the SRS folder into:

Saved Games\DCS\Mods\Aircraft\MyModName\

and modify autoload.lua according to the needing.

The script runs in DCS's GameGUI environment, not Export.lua:
- Put Export. before DCS's export functions: Export.GetDevice(0), Export.LoGetModelTime()
- Use SR.getParam("NAME") instead of get_param_handle("NAME"):get()
- Use SR.getListIndicatorValue(id) instead of list_indication(id)
- Make your own functions and variables local, because other mods share the same globals
- Fill _data.radios as a contiguous array with no gaps, otherwise DCS encodes it as an object and the client rejects the update
- SR.JSON and SRS.JSON are not available; use DCS's net.lua2json and net.json2lua functions instead
