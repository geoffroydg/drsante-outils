// Envoi de touches, presse-papiers prive, fenetre au premier plan (Windows).
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace DrSanteAssistant
{
    // Levee quand Dr Sante n'est plus au premier plan : le collage s'arrete.
    public class FenetreException : Exception
    {
        public FenetreException() : base("FENETRE_DRSANTE") { }
    }

    public static class Natif
    {
        [StructLayout(LayoutKind.Sequential)]
        public struct KEYBDINPUT { public ushort wVk; public ushort wScan; public uint dwFlags; public uint time; public IntPtr dwExtraInfo; }
        [StructLayout(LayoutKind.Sequential)]
        public struct MOUSEINPUT { public int dx; public int dy; public uint mouseData; public uint dwFlags; public uint time; public IntPtr dwExtraInfo; }
        [StructLayout(LayoutKind.Explicit)]
        public struct UNION { [FieldOffset(0)] public MOUSEINPUT mi; [FieldOffset(0)] public KEYBDINPUT ki; }
        [StructLayout(LayoutKind.Sequential)]
        public struct INPUT { public uint type; public UNION u; }

        [DllImport("user32.dll", SetLastError = true)] public static extern uint SendInput(uint n, INPUT[] inputs, int size);
        [DllImport("user32.dll")] public static extern short GetAsyncKeyState(int vk);
        [DllImport("user32.dll")] public static extern uint MapVirtualKey(uint code, uint type);
        [DllImport("user32.dll")] public static extern bool BlockInput(bool bloquer);
        [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
        [DllImport("user32.dll")] public static extern bool BringWindowToTop(IntPtr h);
        [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
        [DllImport("user32.dll")] public static extern bool AttachThreadInput(uint a, uint b, bool attacher);
        [DllImport("kernel32.dll")] public static extern uint GetCurrentThreadId();
        [DllImport("user32.dll", SetLastError = true)] public static extern bool OpenClipboard(IntPtr h);
        [DllImport("user32.dll")] public static extern bool EmptyClipboard();
        [DllImport("user32.dll")] public static extern bool CloseClipboard();
        [DllImport("user32.dll")] public static extern IntPtr SetClipboardData(uint fmt, IntPtr h);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern uint RegisterClipboardFormat(string nom);
        [DllImport("kernel32.dll")] public static extern IntPtr GlobalAlloc(uint flags, UIntPtr taille);
        [DllImport("kernel32.dll")] public static extern IntPtr GlobalLock(IntPtr h);
        [DllImport("kernel32.dll")] public static extern bool GlobalUnlock(IntPtr h);
        [DllImport("kernel32.dll")] public static extern IntPtr GlobalFree(IntPtr h);
        public delegate bool EnumWindowsProc(IntPtr h, IntPtr p);
        [DllImport("user32.dll")] public static extern bool EnumWindows(EnumWindowsProc f, IntPtr p);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetClassName(IntPtr h, StringBuilder sb, int n);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetWindowText(IntPtr h, StringBuilder sb, int n);
    }

    public static class Clavier
    {
        public const string ProcessusDrSante = "DrSanteDesktop"; // SECURITE : fige dans le code
        public static int ToucheMs = 30, RelacheMs = 20;

        const int VK_SHIFT = 0x10, VK_CONTROL = 0x11, VK_MENU = 0x12, VK_LWIN = 0x5B, VK_RWIN = 0x5C;
        const int VK_LSHIFT = 0xA0, VK_RSHIFT = 0xA1, VK_LCONTROL = 0xA2, VK_RCONTROL = 0xA3, VK_LMENU = 0xA4, VK_RMENU = 0xA5;
        const uint KEYUP = 0x2, EXTENDED = 0x1;
        // Marque nos propres frappes : ignorees par les raccourcis
        public static readonly IntPtr Signature = new IntPtr(0x44525341);

        public static bool Enfonce(int vk) { return (Natif.GetAsyncKeyState(vk) & 0x8000) != 0; }

        public static string NomProcessus(IntPtr h)
        {
            if (h == IntPtr.Zero) return "";
            uint pid;
            Natif.GetWindowThreadProcessId(h, out pid);
            try { using (Process p = Process.GetProcessById((int)pid)) return p.ProcessName; }
            catch { return ""; }
        }

        public static bool DrSanteActive()
        {
            return string.Equals(NomProcessus(Natif.GetForegroundWindow()), ProcessusDrSante, StringComparison.OrdinalIgnoreCase);
        }

        public static void VerifierDrSante()
        {
            if (!DrSanteActive()) throw new FenetreException();
        }

        static bool Etendue(int vk)
        {
            return vk >= 0x21 && vk <= 0x2E || vk == VK_RCONTROL || vk == VK_RMENU || vk == VK_LWIN || vk == VK_RWIN;
        }

        static void Evenement(int vk, bool relache)
        {
            var i = new Natif.INPUT { type = 1 };
            i.u.ki.wVk = (ushort)vk;
            i.u.ki.wScan = (ushort)Natif.MapVirtualKey((uint)vk, 0);
            i.u.ki.dwFlags = (relache ? KEYUP : 0) | (Etendue(vk) ? EXTENDED : 0);
            i.u.ki.dwExtraInfo = Signature;
            Natif.SendInput(1, new[] { i }, Marshal.SizeOf(typeof(Natif.INPUT)));
        }

        // Equivalent de SetKeyDelay(30, 20) d'AutoHotkey
        public static void Appuyer(Raccourci r)
        {
            var mods = new List<int>();
            if (r.Ctrl) mods.Add(VK_LCONTROL);
            if (r.Alt) mods.Add(VK_LMENU);
            if (r.Maj) mods.Add(VK_LSHIFT);
            if (r.Win) mods.Add(VK_LWIN);
            foreach (int m in mods) { Evenement(m, false); Thread.Sleep(ToucheMs); }
            Evenement(r.Vk, false);
            Thread.Sleep(RelacheMs);
            Evenement(r.Vk, true);
            Thread.Sleep(ToucheMs);
            for (int k = mods.Count - 1; k >= 0; k--) { Evenement(mods[k], true); Thread.Sleep(ToucheMs); }
        }

        public static void Ctrl(char lettre) { Appuyer(new Raccourci { Ctrl = true, Vk = char.ToUpperInvariant(lettre) }); }
        public static void CtrlTouche(int vk) { Appuyer(new Raccourci { Ctrl = true, Vk = vk }); }

        // Avant un collage : attend le relachement de Ctrl/Alt/Maj/Win (1,5 s max),
        // bloque clavier et souris (administrateur seulement), relache les
        // modificateurs encore enfonces. PIEGE : relacher Alt ou Win seul ouvre le
        // menu de l'application / le menu Demarrer -> Ctrl presse AVANT.
        public static void PreparerEnvoi(int toucheMs, int relacheMs)
        {
            ToucheMs = toucheMs; RelacheMs = relacheMs;
            int[] mods = { VK_LCONTROL, VK_RCONTROL, VK_LMENU, VK_RMENU, VK_LSHIFT, VK_RSHIFT, VK_LWIN, VK_RWIN };
            var chrono = Stopwatch.StartNew();
            while (chrono.ElapsedMilliseconds < 1500)
            {
                bool tenue = false;
                foreach (int k in mods) if (Enfonce(k)) { tenue = true; break; }
                if (!tenue) break;
                Thread.Sleep(30);
            }
            try { Natif.BlockInput(true); } catch { }
            Evenement(VK_LCONTROL, false);
            Thread.Sleep(ToucheMs);
            foreach (int k in new[] { VK_LWIN, VK_RWIN, VK_LMENU, VK_RMENU, VK_LSHIFT, VK_RSHIFT, VK_RCONTROL })
                if (Enfonce(k)) { Evenement(k, true); Thread.Sleep(ToucheMs); }
            Evenement(VK_LCONTROL, true);
            Thread.Sleep(150);
        }

        public static void Debloquer() { try { Natif.BlockInput(false); } catch { } }

        public static void PremierPlan(IntPtr h)
        {
            if (h == IntPtr.Zero) return;
            uint pid;
            uint fg = Natif.GetWindowThreadProcessId(Natif.GetForegroundWindow(), out pid);
            uint moi = Natif.GetCurrentThreadId();
            bool attache = fg != moi && Natif.AttachThreadInput(moi, fg, true);
            Natif.SetForegroundWindow(h);
            Natif.BringWindowToTop(h);
            if (attache) Natif.AttachThreadInput(moi, fg, false);
        }

        // Lecture du presse-papiers (quelques essais : il peut etre occupe)
        public static string LirePressePapiers()
        {
            for (int i = 0; i < 10; i++)
            {
                try { return Clipboard.ContainsText() ? Clipboard.GetText(TextDataFormat.UnicodeText) : ""; }
                catch (ExternalException) { Thread.Sleep(30); }
            }
            return "";
        }

        // SECURITE : texte exclu de l'historique Windows (Win+V) et du cloud.
        static readonly uint FmtHisto = Natif.RegisterClipboardFormat("CanIncludeInClipboardHistory");
        static readonly uint FmtCloud = Natif.RegisterClipboardFormat("CanUploadToCloudClipboard");

        public static void CopierPrive(IntPtr fenetre, string texte)
        {
            texte = texte ?? "";
            bool ok = false;
            for (int essai = 0; essai < 10 && !ok; essai++)
            {
                if (!Natif.OpenClipboard(fenetre)) { Thread.Sleep(20); continue; }
                try
                {
                    Natif.EmptyClipboard();
                    byte[] octets = Encoding.Unicode.GetBytes(texte + "\0");
                    IntPtr h = Natif.GlobalAlloc(0x2, (UIntPtr)octets.Length);
                    IntPtr p = Natif.GlobalLock(h);
                    Marshal.Copy(octets, 0, p, octets.Length);
                    Natif.GlobalUnlock(h);
                    ok = Natif.SetClipboardData(13, h) != IntPtr.Zero;
                    if (!ok) Natif.GlobalFree(h);
                    foreach (uint fmt in new[] { FmtHisto, FmtCloud })
                    {
                        IntPtr z = Natif.GlobalAlloc(0x2, (UIntPtr)4);
                        Marshal.WriteInt32(Natif.GlobalLock(z), 0);
                        Natif.GlobalUnlock(z);
                        if (Natif.SetClipboardData(fmt, z) == IntPtr.Zero) Natif.GlobalFree(z);
                    }
                }
                finally { Natif.CloseClipboard(); }
            }
            if (!ok || LirePressePapiers() != texte)
            {
                try { if (texte == "") Clipboard.Clear(); else Clipboard.SetText(texte, TextDataFormat.UnicodeText); } catch { }
            }
        }

        // L'outil AutoHotkey est-il deja lance ? (raccourcis en double sinon)
        public static bool AutoHotkeyLance()
        {
            bool trouve = false;
            Natif.EnumWindows(delegate(IntPtr h, IntPtr p)
            {
                var c = new StringBuilder(64);
                Natif.GetClassName(h, c, 64);
                if (c.ToString() == "AutoHotkey")
                {
                    var t = new StringBuilder(512);
                    Natif.GetWindowText(h, t, 512);
                    if (t.ToString().IndexOf("DrSante.ahk", StringComparison.OrdinalIgnoreCase) >= 0) { trouve = true; return false; }
                }
                return true;
            }, IntPtr.Zero);
            return trouve;
        }
    }
}
