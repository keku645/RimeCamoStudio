using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Interop;
using RimeCamoStudio.Catalog;

namespace RimeCamoStudio;

public static partial class Program
{
    [DllImport("user32.dll")]
    private static extern bool PrintWindow(IntPtr p_Window, IntPtr p_DeviceContext, uint p_Flags);

    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(IntPtr p_Window, out NativeRect p_Rect);

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeRect
    {
        public int Left, Top, Right, Bottom;
    }

    /// <summary>
    /// --readmeshot &lt;file.camo.json&gt; &lt;out-dir&gt; [weapon folder]: pictures of the studio for its README. The REAL window is shown (on the
    /// second monitor when there is one), the saved camo opened as "Open camo…" opens it and the weapon picked; then the window is
    /// captured as the screen draws it — the 3D view included, which a picture of the WPF tree cannot hold — in the graph view and in
    /// sticker mode. The Output is emptied before each picture (it names the folders of the machine it runs on). The window is not
    /// headless, so the settings it reads must be a COPY pointed at by RSE_SETTINGS, holding the folders to show.
    /// </summary>
    private static int ReadmeShot(string p_Camo, string p_OutputDir, string p_Weapon)
    {
        if (RimeShaderEditor.EditorSettings.PathOverride == null)
        {
            Console.Error.WriteLine("READMESHOT: point RSE_SETTINGS at a copy of a settings file (the window reads and may write it).");
            return 2;
        }

        RimeShaderEditor.MainWindow.Headless = false;
        _ = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        Directory.CreateDirectory(p_OutputDir);

        var s_Weapons = WeaponCatalog.Load();
        var s_Session = new CamoSession(s_Weapons, HookPool.Load(s_Weapons));
        var s_Editor = CreateWindow(s_Session);
        WireSimpleMode(s_Editor, s_Session, false);

        // on the second monitor when there is one, at a size a README shows well
        var s_Screen = System.Windows.Forms.Screen.AllScreens.FirstOrDefault(p_S => !p_S.Primary) ?? System.Windows.Forms.Screen.PrimaryScreen!;
        s_Editor.WindowStartupLocation = WindowStartupLocation.Manual;
        s_Editor.Left = s_Screen.WorkingArea.Left + 10;
        s_Editor.Top = s_Screen.WorkingArea.Top + 10;
        s_Editor.Width = 1600;
        s_Editor.Height = 900;
        s_Editor.Show();

        void Settle(int p_Ms) => Pump(Task.Delay(p_Ms), TimeSpan.FromSeconds(60));
        Settle(1500);

        var s_Before = s_Editor.LastMeshPick;
        if (!s_Session.OpenCamoFrom(s_Editor, p_Camo))
        {
            Console.Error.WriteLine($"READMESHOT: '{p_Camo}' did not open.");
            s_Editor.Close();
            return 1;
        }

        if (s_Editor.LastMeshPick is { } s_Opened && !ReferenceEquals(s_Opened, s_Before))
            Pump(s_Opened, TimeSpan.FromMinutes(3));
        Settle(1000);

        var s_Entry = s_Weapons.Weapons.FirstOrDefault(p_W => p_W.Folder.Equals(p_Weapon, StringComparison.OrdinalIgnoreCase));
        if (s_Entry?.PreviewMesh is { } s_Mesh)
        {
            s_Before = s_Editor.LastMeshPick;
            s_Editor.MeshList.SelectedItem = s_Editor.MeshList.Items.OfType<RimeShaderEditor.MainWindow.CamoWeapon>()
                .FirstOrDefault(p_W => p_W.Mesh.Equals(s_Mesh, StringComparison.OrdinalIgnoreCase));
            if (s_Editor.LastMeshPick is { } s_Pick && !ReferenceEquals(s_Pick, s_Before))
                Pump(s_Pick, TimeSpan.FromMinutes(3));
        }
        else
        {
            Console.WriteLine($"READMESHOT: no weapon '{p_Weapon}' in the catalogue — the camo's own subject stays on screen.");
        }

        Settle(2500);

        void Capture(string p_Name)
        {
            s_Editor.LogBox.Text = "";
            Settle(800);
            var s_Handle = new WindowInteropHelper(s_Editor).Handle;
            GetWindowRect(s_Handle, out var s_Rect);
            using var s_Bitmap = new System.Drawing.Bitmap(s_Rect.Right - s_Rect.Left, s_Rect.Bottom - s_Rect.Top);
            using (var s_Graphics = System.Drawing.Graphics.FromImage(s_Bitmap))
            {
                var s_Dc = s_Graphics.GetHdc();
                // PW_RENDERFULLCONTENT: the window as composed, Direct3D content included, even under another window
                PrintWindow(s_Handle, s_Dc, 2);
                s_Graphics.ReleaseHdc(s_Dc);
            }

            var s_Path = Path.Combine(p_OutputDir, p_Name + ".png");
            s_Bitmap.Save(s_Path, System.Drawing.Imaging.ImageFormat.Png);
            Console.WriteLine($"READMESHOT: {s_Path} ({s_Bitmap.Width}x{s_Bitmap.Height})");
        }

        // the weapon three-quarters from its left (the side its emblem is on, the one its owner sees), the whole graph on the canvas
        s_Editor.SetPreviewView((float) (-Math.PI / 2 + 0.6), 0.2f, 1.35f);
        s_Editor.Canvas.FrameGraph();
        Settle(1500);
        Capture("1_graph");

        s_Session.StartStickers(s_Editor);
        Settle(2500);
        s_Editor.SetPreviewView((float) (-Math.PI / 2 + 0.6), 0.2f, 1.25f);
        Settle(2000);
        Capture("2_stickers");

        s_Editor.Close();
        return 0;
    }
}
