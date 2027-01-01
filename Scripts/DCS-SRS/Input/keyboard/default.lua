-- SRS overlay controls. They appear as the "DCS-SRS" page in Options > Controls.
-- The down numbers are our own command numbers: DCS-SRS-ControlsGameGUI.lua says what each one does.
return {
keyCommands = {
{combos = {{key = 'Esc', reformers = {'LCtrl', 'LShift'}}, {key = 'Esc', reformers = {'RCtrl', 'RShift'}}}, down = -9101, name = _("Overlay: cycle mode"),            category = _("SRS Overlay")},
{                                                          down = -9102, name = _("Overlay: show / hide"),           category = _("SRS Overlay")},
{                                                          down = -9103, name = _("Overlay: full"),                  category = _("SRS Overlay")},
{                                                          down = -9104, name = _("Overlay: minimum"),               category = _("SRS Overlay")},
{                                                          down = -9105, name = _("Overlay: minimum with volume"),   category = _("SRS Overlay")},
{                                                          down = -9106, name = _("Overlay: transmit / receive only"), category = _("SRS Overlay")},
{combos = {{key = 'F9', reformers = {'LCtrl', 'LShift'}}}, down = -9107, name = _("Control panel: show / hide"),     category = _("SRS Control Panel")},
},
}
