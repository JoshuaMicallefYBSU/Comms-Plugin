using System.ComponentModel.Composition;
using System.Windows.Forms;
using vatsys;
using vatsys.Plugin;

namespace CommsInfoPlugin;

[Export(typeof(IPlugin))]
public class Plugin : IPlugin
{
    public const string Name = "CommsInfo Plugin";

    string IPlugin.Name => Name;

    CommsInfoWindow? _window;

    // Owned here rather than by the window, and started immediately, so transmissions are
    // already being recorded from the moment the plugin loads - not just from whenever the
    // controller happens to first open the window.
    readonly TransmissionTracker _transmissionTracker = new();

    public Plugin()
    {
        var menuItem = new CustomToolStripMenuItem(
            CustomToolStripMenuItemWindowType.Main,
            CustomToolStripMenuItemCategory.Windows,
            new ToolStripMenuItem("Frequency Info"));
        menuItem.Item.Click += (_, _) => OpenCommsInfo();

        MMI.AddCustomMenuItem(menuItem);
    }

    void OpenCommsInfo()
    {
        // CommsInfoWindow hides rather than closes, so once created the same instance
        // is reused (and its event subscriptions stay alive) for the plugin's lifetime.
        _window ??= new CommsInfoWindow(_transmissionTracker);

        if (!_window.Visible)
        {
            _window.Show(Application.OpenForms["MainForm"]);
        }

        _window.BringToFront();
    }

    public void OnFDRUpdate(FDP2.FDR updated)
    {
        // Not used - CommsInfo does not react to flight data updates.
    }

    public void OnRadarTrackUpdate(RDP.RadarTrack updated)
    {
        // Not used - CommsInfo does not react to radar track updates.
    }
}
