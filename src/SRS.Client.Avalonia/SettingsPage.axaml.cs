using System;
using Avalonia.Controls;

namespace SRS.Client.Avalonia;

/// <summary>The settings page. Shows a <see cref="ViewModels.SettingsViewModel" />.</summary>
public partial class SettingsPage : UserControl
{
    public SettingsPage()
    {
        InitializeComponent();
    }

    public static bool IsWindows { get; } = OperatingSystem.IsWindows();

    /// <summary>Why something is greyed out, if it is.</summary>
    public static string? OnlyWindows { get; } = IsWindows ? null : "Only on Windows";
}
