// NJ-Flush: Nader Alzghoul's signature in the Settings About card (NJ-Kit nj-signature-kit, native step 4): the still signature at rest,
// the write clip when the mouse enters, the flourish clip on a click, then back to the still. The clips (brand/signature) are GIFs rendered
// in this card's own colours (surface #141F2E, ink #E6EDF3, glow #22D3EE) at twice the size they are shown at, for high-DPI screens.
// Windows "Show animations" off: the still only. The clips are decoded frame by frame while they play, never kept in memory.
using System;
using System.Reflection;
using W = System.Windows;
using WC = System.Windows.Controls;
using WM = System.Windows.Media;
using WMI = System.Windows.Media.Imaging;

static class Signature {
    const double Width = 420, Height = 175;   // the clips are 600 x 250: shown at 70%, sharp up to 143% display scaling, sharper below

    static WMI.BitmapSource Still() {
        using (var st = Assembly.GetExecutingAssembly().GetManifestResourceStream("sig-still.png"))
            return WMI.BitmapFrame.Create(st, WMI.BitmapCreateOptions.PreservePixelFormat, WMI.BitmapCacheOption.OnLoad);
    }

    public static WC.Image Create() {
        var still = Still();
        var img = new WC.Image { Source = still, Width = Width, Height = Height, Stretch = WM.Stretch.Uniform, Cursor = W.Input.Cursors.Hand,
                                 HorizontalAlignment = W.HorizontalAlignment.Center, Margin = new W.Thickness(0, 4, 0, 4),
                                 FlowDirection = W.FlowDirection.LeftToRight };   // a signature is never mirrored, not even in Arabic
        W.Automation.AutomationProperties.SetName(img, "Nader Alzghoul");
        WM.RenderOptions.SetBitmapScalingMode(img, WM.BitmapScalingMode.HighQuality);
        var timer = new W.Threading.DispatcherTimer();
        WMI.BitmapDecoder dec = null; System.IO.Stream stream = null; int at = 0;
        Action stop = delegate {
            timer.Stop(); dec = null;
            if (stream != null) { stream.Dispose(); stream = null; }
            img.Source = still;
        };
        Action step = null;
        step = delegate {
            if (dec == null || at >= dec.Frames.Count) { stop(); return; }
            var f = dec.Frames[at++]; img.Source = f;
            var md = f.Metadata as WMI.BitmapMetadata; object d = md == null ? null : md.GetQuery("/grctlext/Delay"); int cs = d is ushort ? (ushort)d : 4;   // GIF delays are in 1/100 s
            timer.Interval = TimeSpan.FromMilliseconds(Math.Max(20, cs * 10));
        };
        timer.Tick += delegate { step(); };
        Action<string, bool> play = delegate(string clip, bool isClick) {
            if (!W.SystemParameters.ClientAreaAnimation) return;   // Windows "Show animations" is off
            if (!isClick && timer.IsEnabled) return;               // hover never cuts a running clip; a click always starts the flourish
            stop();
            try {
                stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(clip);
                dec = new WMI.GifBitmapDecoder(stream, WMI.BitmapCreateOptions.PreservePixelFormat, WMI.BitmapCacheOption.OnDemand);
                at = 0; step(); timer.Start();
            } catch (Exception) { stop(); }
        };
        img.MouseEnter += delegate { play("sig-write.gif", false); };
        img.MouseLeftButtonUp += delegate { play("sig-flourish.gif", true); };
        img.Unloaded += delegate { stop(); };
        return img;
    }
}
