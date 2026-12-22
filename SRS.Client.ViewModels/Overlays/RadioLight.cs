namespace Ciribob.DCS.SimpleRadio.Standalone.Client.ViewModels;

/// <summary>What the light of a radio says. The colours are up to the view.</summary>
public enum RadioLight
{
    /// <summary>There is no such radio.</summary>
    Off,
    Idle,
    Selected,

    /// <summary>It transmits together with the selected radio.</summary>
    Simultaneous,

    /// <summary>Someone is talking on it. For a radio that is the user, on the intercom it can be anyone.</summary>
    Active,

    /// <summary>The user is talking on another radio and on this one at the same time.</summary>
    ActiveSimultaneous
}

public enum Reception
{
    None,
    Main,

    /// <summary>On the guard frequency.</summary>
    Guard
}