local function exportRadioF104G(_data, SR)

    _data.capabilities = { dcsPtt = false, dcsIFF = false, dcsRadioSwitch = false, intercomHotMic = false, desc = "" }

    -- AN/ARC-552 UHF command radio
    _data.radios[2].name = "AN/ARC-552"
    _data.radios[2].freq = SR.getRadioFrequency(6)
    _data.radios[2].modulation = 0
    _data.radios[2].volume = SR.getRadioVolume(0, 594, { 0.0, 1.0 }, false)
    _data.radios[2].freqMin = 225.000e6
    _data.radios[2].freqMax = 399.950e6
    _data.radios[2].model = SR.RadioModels.AN_ARC51

    -- guard receiver
    local functionSwitch = SR.getSelectorPosition(595, 0.1)
    -- Function switch positions: 0=OFF, 1=T/R, 2=T/R+G, 3=ADF
    if functionSwitch == 2 and _data.radios[2].freq > 1000 then
        _data.radios[2].secFreq = 243.0 * 1000000
    end

    -- TR-3 emergency UHF radio
    -- In the module this radio is only powered (is_on) with the guarded RCV - RCV/XMT switch
    -- at argument 597 = 1; with the switch at 0 it shows as off on every channel
    _data.radios[3].name = "TR-3"
    _data.radios[3].freq = SR.getRadioFrequency(7)
    _data.radios[3].modulation = 0
    -- volume knob argument decreases when turned clockwise
    _data.radios[3].volume = SR.getRadioVolume(0, 598, { 0.0, 1.0 }, true)
    _data.radios[3].freqMin = 242.000e6
    _data.radios[3].freqMax = 244.000e6
    _data.radios[3].model = SR.RadioModels.AN_ARC51

    local emerChannel = SR.getSelectorPosition(599, 0.1)
    -- Channel select switch positions: 0=OFF, 1=CH 1, 2=CH 2, 3=GUARD
    if (emerChannel == 1 or emerChannel == 2) and _data.radios[3].freq > 1000 then
        _data.radios[3].channel = emerChannel
    end

    -- Expansion Radio - Server Side Controlled
    _data.radios[4].name = "AN/ARC-186(V)"
    _data.radios[4].freq = 124.8 * 1000000
    _data.radios[4].modulation = 0
    _data.radios[4].secFreq = 121.5 * 1000000
    _data.radios[4].volume = 1.0
    _data.radios[4].freqMin = 116 * 1000000
    _data.radios[4].freqMax = 151.975 * 1000000
    _data.radios[4].volMode = 1
    _data.radios[4].freqMode = 1
    _data.radios[4].expansion = true
    _data.radios[4].model = SR.RadioModels.AN_ARC186

    _data.selected = 1
    _data.control = 0

    if SR.getAmbientVolumeEngine() > 10 then
        _data.ambient = { vol = 0.2, abType = 'jet' }
    else
        _data.ambient = { vol = 0, abType = 'jet' }
    end

    return _data
end

local result = {
    register = function(SR)
        SR.exporters["F-104G"] = exportRadioF104G
    end,
}
return result
