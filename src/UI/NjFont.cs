using System;
using System.IO;
using System.Reflection;
using WM = System.Windows.Media;

// NJ Sans (NJ-Font, SIL OFL) ships inside the exe. WPF and GDI read a font from a file, so it is written once to the app's own folder.
static class NjFont {
    static readonly string[] Files = { "NJSans-Regular.ttf", "NJSans-SemiBold.ttf", "NJSans-Bold.ttf", "OFL-NJ-Font.txt" };
    static string family;
    public static string Family { get { return family ?? (family = Extract()); } }
    public static string Xaml { get { return System.Security.SecurityElement.Escape(Family); } }
    public static WM.FontFamily Wpf() { return new WM.FontFamily(Family); }
    public static string Dir { get { return Path.Combine(App.Dir, "fonts", "nj-1.0"); } }
    static string Extract() {
        try {
            Directory.CreateDirectory(Dir);
            foreach (var name in Files)
                using (var from = Assembly.GetExecutingAssembly().GetManifestResourceStream(name)) {
                    string to = Path.Combine(Dir, name);
                    if (File.Exists(to) && new FileInfo(to).Length == from.Length) continue;
                    using (var file = File.Create(to)) from.CopyTo(file);
                }
            return new Uri(Dir + "\\").AbsoluteUri + "#NJ Sans, Segoe UI";
        } catch (Exception) { return "Segoe UI"; }   // a locked or read-only folder must not stop the app
    }
}
