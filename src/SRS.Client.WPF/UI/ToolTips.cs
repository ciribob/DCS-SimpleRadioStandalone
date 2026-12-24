using System.Windows;
using System.Windows.Controls;
using SRS.Texts;

namespace SRS.Client.WPF.UI;

public static class ToolTips
{
    public static ToolTip ExternalAWACSMode;
    public static ToolTip ExternalAWACSModeName;
    public static ToolTip ExternalAWACSModePassword;

    public static void Init()
    {
        ExternalAWACSMode = new ToolTip();
        var externalAWACSModeContent = new StackPanel();

        externalAWACSModeContent.Children.Add(new TextBlock
        {
            Text = ClientTexts.ToolTipEAMButton,
            FontWeight = FontWeights.Bold
        });
        externalAWACSModeContent.Children.Add(new TextBlock
        {
            Text = ClientTexts.ToolTipEAMButtonL1
        });
        externalAWACSModeContent.Children.Add(new TextBlock
        {
            Text = ClientTexts.ToolTipEAMButtonL2
        });

        ExternalAWACSMode.Content = externalAWACSModeContent;


        ExternalAWACSModeName = new ToolTip();
        var externalAWACSModeNameContent = new StackPanel();

        externalAWACSModeNameContent.Children.Add(new TextBlock
        {
            Text = ClientTexts.ToolTipEAMName,
            FontWeight = FontWeights.Bold
        });
        externalAWACSModeNameContent.Children.Add(new TextBlock
        {
            Text = ClientTexts.ToolTipEAMNameL1
        });

        ExternalAWACSModeName.Content = externalAWACSModeNameContent;


        ExternalAWACSModePassword = new ToolTip();
        var externalAWACSModePasswordContent = new StackPanel();

        externalAWACSModePasswordContent.Children.Add(new TextBlock
        {
            Text = ClientTexts.ToolTipEAMPassword,
            FontWeight = FontWeights.Bold
        });
        externalAWACSModePasswordContent.Children.Add(new TextBlock
        {
            Text = ClientTexts.ToolTipEAMPasswordL1
        });
        externalAWACSModePasswordContent.Children.Add(new TextBlock
        {
            Text = ClientTexts.ToolTipEAMPasswordL2
        });

        ExternalAWACSModePassword.Content = externalAWACSModePasswordContent;
    }
}