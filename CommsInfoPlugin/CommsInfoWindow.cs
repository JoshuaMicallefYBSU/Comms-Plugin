using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using vatsys;

namespace CommsInfoPlugin;

public class CommsInfoWindow : BaseForm
{
    const string NoneSelected = "No pilot selected";
    const string NoTransmissions = "null";
    const string NoHistory = "No prior transmissions";
    const string NoTunedFrequencies = "-";
    const int RecentTransmitCount = 5;

    readonly TransmissionTracker _transmissionTracker;
    readonly TransceiverDataService _transceiverData = new();

    readonly TextLabel _callsignValueLabel;
    readonly TextLabel _currentlyTransmittingValueLabel;
    readonly TextLabel _historyToggle;
    readonly TextLabel _historyFieldLabel;
    readonly TextLabel _historyEmptyLabel;
    readonly TextLabel[] _recentTransmitLabels = new TextLabel[RecentTransmitCount];
    readonly FlowLayoutPanel[] _recentTransmitRows = new FlowLayoutPanel[RecentTransmitCount];
    readonly FlowLayoutPanel _historyContainer;
    readonly TextLabel _tunedFrequenciesValueLabel;
    readonly TableLayoutPanel _fieldsLayout;

    bool _historyExpanded;

    public CommsInfoWindow(TransmissionTracker transmissionTracker)
    {
        _transmissionTracker = transmissionTracker;

        Text = "CommsInfo";
        Name = nameof(CommsInfoWindow);
        StartPosition = FormStartPosition.CenterParent;
        HasMaximizeButton = false;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        MinimumSize = new Size(450, 0);
        MaximumSize = new Size(450, 600);

        // Match the rest of vatSys: info windows like RequestHelpWindow ("Supervisor Help")
        // hide rather than dispose on close, so the single instance's event subscriptions
        // below stay valid for the lifetime of the app.
        HideOnClose = true;

        BackColor = Colours.GetColour(Colours.Identities.WindowBackground);

        // A single TableLayoutPanel, so the history section lines up directly under the
        // Currently Transmitting value instead of its label. Its row auto-sizing correctly
        // collapses to zero height when the history section is hidden, unlike a plain Panel
        // with AutoSize=true.
        _fieldsLayout = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 2,
            RowCount = 4,
            Margin = Padding.Empty
        };
        _fieldsLayout.ColumnStyles.Add(new ColumnStyle());
        _fieldsLayout.ColumnStyles.Add(new ColumnStyle());
        _fieldsLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        _fieldsLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        _fieldsLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        _fieldsLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        _callsignValueLabel = CreateValueLabel();

        var currentlyTransmittingRow = new FlowLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            Margin = Padding.Empty
        };
        _currentlyTransmittingValueLabel = CreateValueLabel();
        _currentlyTransmittingValueLabel.TextAlign = ContentAlignment.TopLeft;
        _historyToggle = CreateHistoryToggle();
        currentlyTransmittingRow.Controls.Add(_currentlyTransmittingValueLabel);
        currentlyTransmittingRow.Controls.Add(CreatePlayButton());
        currentlyTransmittingRow.Controls.Add(_historyToggle);

        _historyFieldLabel = CreateFieldLabel("Recent Transmit:");
        _historyFieldLabel.Visible = false;

        _historyEmptyLabel = CreateHistoryEntryLabel(NoHistory);

        _historyContainer = new FlowLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            Margin = Padding.Empty,
            Visible = false
        };
        _historyContainer.Controls.Add(_historyEmptyLabel);

        for (var i = 0; i < RecentTransmitCount; i++)
        {
            var row = new FlowLayoutPanel
            {
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                FlowDirection = FlowDirection.LeftToRight,
                WrapContents = false,
                Margin = Padding.Empty,
                Visible = false
            };
            var label = CreateHistoryEntryLabel("");
            // Play button comes before the callsign here, unlike the Currently Transmitting row.
            row.Controls.Add(CreatePlayButton());
            row.Controls.Add(label);

            _recentTransmitLabels[i] = label;
            _recentTransmitRows[i] = row;
            _historyContainer.Controls.Add(row);
        }

        _tunedFrequenciesValueLabel = CreateValueLabel();

        _fieldsLayout.Controls.Add(CreateFieldLabel("Selected Pilot:"), 0, 0);
        _fieldsLayout.Controls.Add(_callsignValueLabel, 1, 0);
        _fieldsLayout.Controls.Add(CreateFieldLabel("Tuned Frequencies:"), 0, 1);
        _fieldsLayout.Controls.Add(_tunedFrequenciesValueLabel, 1, 1);
        _fieldsLayout.Controls.Add(CreateFieldLabel("Currently Transmitting:"), 0, 2);
        _fieldsLayout.Controls.Add(currentlyTransmittingRow, 1, 2);
        _fieldsLayout.Controls.Add(_historyFieldLabel, 0, 3);
        _fieldsLayout.Controls.Add(_historyContainer, 1, 3);

        Controls.Add(_fieldsLayout);

        MMI.SelectedTrackChanged += MMI_SelectedTrackChanged;
        _transmissionTracker.Updated += TransmissionTracker_Updated;
        _transceiverData.DataUpdated += TransceiverData_DataUpdated;

        UpdateSelectedCallsign();
        UpdateTunedFrequencies();
        RefreshTransmissions();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
            _transceiverData.Dispose();

        base.Dispose(disposing);
    }

    static TextLabel CreateFieldLabel(string text) => new()
    {
        AutoSize = true,
        Anchor = AnchorStyles.Right,
        Font = new Font("Terminus (TTF)", 16f, FontStyle.Bold, GraphicsUnit.Pixel),
        HasBorder = false,
        InteractiveText = false,
        Margin = new Padding(3, 2, 3, 2),
        Text = text,
        TextAlign = ContentAlignment.MiddleRight
    };

    static TextLabel CreateValueLabel() => new()
    {
        AutoSize = true,
        Anchor = AnchorStyles.Left,
        Font = new Font("Terminus (TTF)", 16f, FontStyle.Bold, GraphicsUnit.Pixel),
        HasBorder = false,
        InteractiveText = true,
        Margin = new Padding(3, 2, 3, 2),
        TextAlign = ContentAlignment.MiddleLeft
    };

    static TextLabel CreateHistoryEntryLabel(string text) => new()
    {
        AutoSize = true,
        Anchor = AnchorStyles.Left,
        Font = new Font("Terminus (TTF)", 14f, FontStyle.Bold, GraphicsUnit.Pixel),
        HasBorder = false,
        InteractiveText = true,
        Margin = new Padding(3, 2, 3, 2),
        Text = text,
        TextAlign = ContentAlignment.MiddleLeft
    };

    // Placeholder only for now - not wired up to anything yet. A circular rewind/replay icon,
    // styled as a small bordered button so it reads as its own control, unlike the plain-text
    // expand/collapse chevron.
    static TextLabel CreatePlayButton() => new()
    {
        AutoSize = false,
        Size = new Size(22, 20),
        Anchor = AnchorStyles.Left,
        Cursor = Cursors.Hand,
        Font = new Font("Terminus (TTF)", 12f, FontStyle.Bold, GraphicsUnit.Pixel),
        HasBorder = true,
        InteractiveText = true,
        Margin = new Padding(6, 2, 3, 2),
        Padding = new Padding(0, 0, 0, 2),
        Text = "↺",
        TextAlign = ContentAlignment.MiddleCenter
    };

    TextLabel CreateHistoryToggle()
    {
        var toggle = new TextLabel
        {
            AutoSize = true,
            Anchor = AnchorStyles.Left,
            Cursor = Cursors.Hand,
            Font = new Font("Terminus (TTF)", 16f, FontStyle.Bold, GraphicsUnit.Pixel),
            HasBorder = false,
            InteractiveText = true,
            Margin = new Padding(6, 2, 3, 2),
            Text = "▶",
            TextAlign = ContentAlignment.MiddleLeft
        };
        toggle.Click += HistoryToggle_Click;
        return toggle;
    }

    void HistoryToggle_Click(object? sender, EventArgs e)
    {
        _historyExpanded = !_historyExpanded;
        _historyFieldLabel.Visible = _historyExpanded;
        _historyContainer.Visible = _historyExpanded;
        _historyToggle.Text = _historyExpanded ? "▼" : "▶";
    }

    void TransmissionTracker_Updated(object? sender, EventArgs e)
    {
        if (InvokeRequired)
            BeginInvoke((MethodInvoker)RefreshTransmissions);
        else
            RefreshTransmissions();
    }

    void RefreshTransmissions()
    {
        _currentlyTransmittingValueLabel.Text = BuildCurrentlyTransmittingText();
        UpdateHistoryRows();
    }

    string BuildCurrentlyTransmittingText()
    {
        var live = _transmissionTracker.LiveTransmissions;
        if (live.Count > 0)
        {
            // One line per transmitting callsign - including two people stepping on each
            // other on the same frequency - so simultaneous transmissions are easy to see.
            var lines = live.SelectMany(t => t.Callsigns.Select(callsign =>
                $"{Conversions.FrequencyToString(t.Frequency)}-{callsign}"));
            return string.Join(Environment.NewLine, lines);
        }

        var mostRecent = _transmissionTracker.MostRecent;
        return mostRecent is { } m
            ? $"{Conversions.FrequencyToString(m.Frequency)}-{m.Callsigns}"
            : NoTransmissions;
    }

    void UpdateHistoryRows()
    {
        var recent = _transmissionTracker.GetRecentHistory(RecentTransmitCount);

        _historyEmptyLabel.Visible = recent.Count == 0;

        for (var i = 0; i < RecentTransmitCount; i++)
        {
            if (i < recent.Count)
            {
                var (callsign, frequency) = recent[i];
                _recentTransmitLabels[i].Text = $"{callsign} ({Conversions.FrequencyToString(frequency)})";
                _recentTransmitRows[i].Visible = true;
            }
            else
            {
                _recentTransmitRows[i].Visible = false;
            }
        }
    }

    void MMI_SelectedTrackChanged(object? sender, EventArgs e)
    {
        if (InvokeRequired)
        {
            BeginInvoke((MethodInvoker)(() =>
            {
                UpdateSelectedCallsign();
                UpdateTunedFrequencies();
            }));
        }
        else
        {
            UpdateSelectedCallsign();
            UpdateTunedFrequencies();
        }
    }

    void UpdateSelectedCallsign()
    {
        var pilot = MMI.SelectedTrack?.GetPilot();
        _callsignValueLabel.Text = pilot is null ? NoneSelected : pilot.RealName;
    }

    void TransceiverData_DataUpdated(object? sender, EventArgs e)
    {
        if (InvokeRequired)
            BeginInvoke((MethodInvoker)UpdateTunedFrequencies);
        else
            UpdateTunedFrequencies();
    }

    void UpdateTunedFrequencies()
    {
        var callsign = MMI.SelectedTrack?.GetFDR()?.Callsign;
        if (callsign is not { Length: > 0 })
        {
            _tunedFrequenciesValueLabel.Text = NoTunedFrequencies;
            return;
        }

        var frequencies = _transceiverData.GetFrequencies(callsign)
            .Select(Conversions.FrequencyToString)
            .Distinct()
            .ToArray();

        _tunedFrequenciesValueLabel.Text = frequencies.Length == 0
            ? NoTunedFrequencies
            : string.Join(", ", frequencies);
    }
}
