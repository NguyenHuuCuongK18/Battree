using Battree.Core;

namespace Battree.Tray;

internal sealed class IntervalPrompt : Form
{
    private readonly NumericUpDown _amount = new() { Minimum = 1, Maximum = 86400, Width = 110, ThousandsSeparator = true };
    private readonly ComboBox _unit = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 105 };
    public int Seconds { get; private set; }

    public IntervalPrompt(int seconds)
    {
        Text = "Battery update interval";
        Font = SystemFonts.MessageBoxFont;
        AutoScaleMode = AutoScaleMode.Dpi;
        ClientSize = new Size(330, 151);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false; MinimizeBox = false; ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterScreen;
        var label = new Label { Text = "Check batteries every:", AutoSize = true, Location = new Point(16, 15) };
        _amount.Location = new Point(16, 42); _unit.Location = new Point(135, 42);
        _unit.Items.AddRange(["seconds", "minutes", "hours"]);
        var unit = seconds % 3600 == 0 ? 2 : seconds % 60 == 0 ? 1 : 0;
        _unit.SelectedIndex = unit; _amount.Value = seconds / (unit == 2 ? 3600 : unit == 1 ? 60 : 1);
        var hint = new Label { Text = "5 seconds to 24 hours. Scans never overlap.", AutoSize = true, Location = new Point(16, 76) };
        var ok = new Button { Text = "Save", Location = new Point(153, 110), Size = new Size(75, 26) };
        var cancel = new Button { Text = "Cancel", DialogResult = DialogResult.Cancel, Location = new Point(237, 110), Size = new Size(75, 26) };
        ok.Click += (_, _) =>
        {
            var value = _amount.Value * (_unit.SelectedIndex == 2 ? 3600 : _unit.SelectedIndex == 1 ? 60 : 1);
            if (value < PollingInterval.MinimumSeconds || value > PollingInterval.MaximumSeconds)
            { MessageBox.Show(this, "Enter an interval from 5 seconds to 24 hours.", Text); return; }
            Seconds = (int)value; DialogResult = DialogResult.OK;
        };
        AcceptButton = ok; CancelButton = cancel;
        Controls.AddRange([label, _amount, _unit, hint, ok, cancel]);
    }
}
