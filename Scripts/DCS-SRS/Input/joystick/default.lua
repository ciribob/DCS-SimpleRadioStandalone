-- SRS overlay controls for joysticks. No default buttons: players bind their own.
-- The down numbers are our own command numbers: DCS-SRS-ControlsGameGUI.lua says what each one does.
return {
keyCommands = {
{                                                          down = -9101, name = _("Overlay: cycle mode"),            category = _("SRS Overlay")},
{                                                          down = -9102, name = _("Overlay: show / hide"),           category = _("SRS Overlay")},
{                                                          down = -9103, name = _("Overlay: full"),                  category = _("SRS Overlay")},
{                                                          down = -9104, name = _("Overlay: minimum"),               category = _("SRS Overlay")},
{                                                          down = -9105, name = _("Overlay: minimum with volume"),   category = _("SRS Overlay")},
{                                                          down = -9106, name = _("Overlay: transmit / receive only"), category = _("SRS Overlay")},
{                                                          down = -9107, name = _("Control panel: show / hide"),     category = _("SRS Control Panel")},
},
}
