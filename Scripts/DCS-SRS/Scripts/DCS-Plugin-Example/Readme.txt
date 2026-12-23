Assuming the Mod is named "MyModName", copy the SRS folder into:

Saved Games\DCS\Mods\Aircraft\MyModName\

and modify autoload.lua according to the needing.

The script runs in DCS's GameGUI environment, not Export.lua:
- Put Export. before DCS's export functions: Export.GetDevice(0), Export.LoGetModelTime()
- Use SR.getParam("NAME") instead of get_param_handle("NAME"):get()
- Use SR.getListIndicatorValue(id) instead of list_indication(id)
- Make your own functions and variables local, because other mods share the same globals
