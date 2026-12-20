using System;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;
using TextSwitcher.Desktop;
using TextSwitcher.Conversion;

internal static class Program
{
    [DllImport("user32.dll")] private static extern nint GetForegroundWindow();

    [STAThread]
    static int Main()
    {
        using var form = new Form { Text = "TextSwitcher • проверка автозамены" };
        using var edit = new TextBox { Dock = DockStyle.Top };
        using var rich = new RichTextBox { Dock = DockStyle.Bottom };
        form.Controls.AddRange([edit, rich]);
        int failures = 0;
        form.Shown += async (_, _) =>
        {
            try
            {
                foreach (TextBoxBase field in new TextBoxBase[] { edit, rich })
                foreach (bool automation in new[] { false, true })
                foreach (string trigger in new[] { "винда", "моя винда" })
                {
                    field.Focus();
                    field.Text = "До " + trigger + "после";
                    field.Select(3 + trigger.Length, 0);
                    await Task.Delay(100);
                    nint handle = form.Handle;
                    var target = new WindowInput(handle, field.Handle, 0, (uint)Environment.ProcessId);
                    bool CanEdit() => GetForegroundWindow() == handle && WindowInput.ModifiersReleased();
                    if (!CanEdit())
                        throw new InvalidOperationException("Test window is not foreground.");
                    SendKeys.SendWait(" ");
                    await Task.Delay(35);
                    ReplacementRule[] rules = [new(trigger, "Windows")];
                    bool sent = await Task.Run(() => automation
                        ? AutomationAutoReplacement.TryReplace(target, rules, CanEdit)
                        : EditAutoReplacement.TryReplace(target, rules, CanEdit));
                    await Task.Delay(150);
                    bool ok = sent && field.Text == "До Windows после" &&
                        field.SelectionStart == 11 && field.SelectionLength == 0;
                    Console.WriteLine($"{field.GetType().Name} UIA={automation} {trigger}: {ok}, sent={sent}, [{field.Text}], caret={field.SelectionStart}, selected={field.SelectionLength}");
                    if (!ok) failures++;
                }
            }
            catch (Exception ex) { failures++; Console.WriteLine(ex); }
            finally { form.Close(); }
        };
        Application.Run(form);
        return failures;
    }
}
