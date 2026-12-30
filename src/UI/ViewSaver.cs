// NJ-Flush panel: the Ultra Saver page (1.5). Two controls that must not be mistaken for each other: the button acts now; the switch below only
// lets Windows Energy saver do it. In 1.4 there was only the switch, in Settings, and it read as "turn it on now" (2026-12-30).
using System;
using W = System.Windows;
using WC = System.Windows.Controls;

partial class View {
    void SaverPage(WC.StackPanel body) {
        WC.TextBlock sub;
        var big = Header(body, 4, "", out sub);
        // one button in one place: it says what the next press does
        var label = new WC.TextBlock { VerticalAlignment = W.VerticalAlignment.Center };
        var content = new WC.StackPanel { Orientation = WC.Orientation.Horizontal }; content.Children.Add(label);
        if (Settings.Hotkey && Settings.Keys_[5].Length > 0) content.Children.Add(Kbd(Settings.Keys_[5]));
        bool waiting = false; Action show = null;
        var press = Btn(content, Ident[4], () => {
            if (!Saver.Running) { Say(Tx.T("saver.need_widget"), Amber); return; }
            if (Saver.Busy) return;
            waiting = true; Say(Tx.T("saver.switching")); Saver.Press(!Saver.Active); show();
        });
        press.MinWidth = 200; press.HorizontalAlignment = W.HorizontalAlignment.Left; press.Margin = new W.Thickness(0, Theme.S4, 0, 0); body.Children.Add(press);
        var note = T(Tx.T("saver.note"), Theme.Small, Muted); note.Margin = new W.Thickness(0, Theme.S3, 0, 0); body.Children.Add(note);

        var opt = Card_(body, Tx.T("saver.options"));
        opt.Children.Add(SliderRow(Tx.T("saver.cap"), 20, 100, Settings.SaverCap, 5, Tx.T("fmt.pct"), x => Settings.SaverCap = x));
        opt.Children.Add(Note(Tx.T("saver.cap_note")));
        opt.Children.Add(Toggle(Tx.T("saver.set"), Settings.Saver, x => Settings.Saver = x, Ident[4]));
        opt.Children.Add(Note(Tx.T("saver.set_note")));

        var list = Section(body, Tx.T("saver.does"));
        foreach (string k in new[] { "turbo", "fan", "screen", "disk", "links" }) list.Children.Add(Row(Tx.T("saver.does_" + k), Tx.T("saver.does_" + k + "_d"), null, null));

        show = () => {
            bool on = Saver.Active, busy = Saver.Busy;
            label.Text = Tx.T(busy ? "saver.switching" : on ? "saver.press_off" : "saver.press_on"); press.IsEnabled = !busy;
            big.Text = Tx.T(on ? "tile.saver_on" : "tile.saver_off"); big.Foreground = on ? Ident[4] : Muted;
            string plan = Saver.PlanName() ?? Tx.T("saver.your_plan");
            sub.Text = Tx.F(on ? (Saver.Manual ? "saver.is_manual" : "saver.is_auto") : Saver.Manual ? "saver.is_held" : "saver.is_off", plan);
            if (waiting && !busy) { waiting = false; if (Saver.Failed != null) Say(Tx.F("saver.failed", Saver.Failed), Amber); else Say(Tx.T(on ? "saver.on" : "saver.off")); }
        };
        // faster than the panel's one-second tick, so the answer to a press shows when it is there
        var fast = new W.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(200) };
        fast.Tick += delegate { if (waiting) show(); };
        body.Loaded += delegate { fast.Start(); }; body.Unloaded += delegate { fast.Stop(); };
        tickPage = show;
    }
}
