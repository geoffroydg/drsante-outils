// Raccourcis globaux (clavier + boutons de souris) par crochets bas niveau.
// Les crochets tournent dans un fil dedie : un collage long (fil principal
// occupe) ne les fait jamais expirer.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace DrSanteAssistant
{
    public class Crochets : IDisposable
    {
        [StructLayout(LayoutKind.Sequential)]
        struct KBDLLHOOKSTRUCT { public uint vkCode; public uint scanCode; public uint flags; public uint time; public IntPtr dwExtraInfo; }
        [StructLayout(LayoutKind.Sequential)]
        struct MSLLHOOKSTRUCT { public int x; public int y; public uint mouseData; public uint flags; public uint time; public IntPtr dwExtraInfo; }

        delegate IntPtr Proc(int code, IntPtr w, IntPtr l);
        [DllImport("user32.dll", SetLastError = true)] static extern IntPtr SetWindowsHookEx(int id, Proc f, IntPtr mod, uint thread);
        [DllImport("user32.dll")] static extern bool UnhookWindowsHookEx(IntPtr h);
        [DllImport("user32.dll")] static extern IntPtr CallNextHookEx(IntPtr h, int code, IntPtr w, IntPtr l);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr GetModuleHandle(string nom);
        [DllImport("user32.dll")] static extern bool PostThreadMessage(uint thread, uint msg, IntPtr w, IntPtr l);

        public class Entree
        {
            public Raccourci Touche;
            public bool DansDrSante;
            public Action Action;
        }

        readonly Dictionary<string, Entree> table = new Dictionary<string, Entree>();
        readonly Control invoqueur;
        Proc procClavier, procSouris;
        IntPtr hClavier, hSouris;
        Thread fil;
        uint idFil;
        // Relachement a avaler apres un bouton de souris intercepte
        bool avalerMilieu, avalerX;
        readonly HashSet<int> avalerTouches = new HashSet<int>();

        public Crochets(Control invoqueur) { this.invoqueur = invoqueur; }

        public void Definir(IEnumerable<Entree> entrees)
        {
            lock (table)
            {
                table.Clear();
                foreach (Entree e in entrees) table[e.Touche.Cle()] = e;
            }
        }

        public void Demarrer()
        {
            var pret = new ManualResetEvent(false);
            fil = new Thread(delegate()
            {
                idFil = Natif.GetCurrentThreadId();
                procClavier = Clavier_;
                procSouris = Souris_;
                IntPtr mod = GetModuleHandle(null);
                hClavier = SetWindowsHookEx(13, procClavier, mod, 0);
                hSouris = SetWindowsHookEx(14, procSouris, mod, 0);
                pret.Set();
                Application.Run(); // boucle de messages du fil des crochets
                UnhookWindowsHookEx(hClavier);
                UnhookWindowsHookEx(hSouris);
            });
            fil.IsBackground = true;
            fil.SetApartmentState(ApartmentState.STA);
            fil.Start();
            pret.WaitOne(3000);
        }

        public void Dispose()
        {
            if (fil != null) PostThreadMessage(idFil, 0x0012 /* WM_QUIT */, IntPtr.Zero, IntPtr.Zero);
        }

        Raccourci EtatModificateurs()
        {
            return new Raccourci
            {
                Ctrl = Clavier.Enfonce(0x11),
                Alt = Clavier.Enfonce(0x12),
                Maj = Clavier.Enfonce(0x10),
                Win = Clavier.Enfonce(0x5B) || Clavier.Enfonce(0x5C)
            };
        }

        // Vrai si le raccourci correspond : l'action est lancee dans le fil principal.
        bool Declencher(Raccourci r)
        {
            Entree e;
            lock (table) { if (!table.TryGetValue(r.Cle(), out e)) return false; }
            if (e.DansDrSante && !Clavier.DrSanteActive()) return false;
            try { invoqueur.BeginInvoke(e.Action); } catch { return false; }
            return true;
        }

        IntPtr Clavier_(int code, IntPtr w, IntPtr l)
        {
            if (code >= 0)
            {
                var k = (KBDLLHOOKSTRUCT)Marshal.PtrToStructure(l, typeof(KBDLLHOOKSTRUCT));
                bool injecte = (k.flags & 0x10) != 0;
                int msg = w.ToInt32();
                int vk = (int)k.vkCode;
                bool estModif = vk >= 0xA0 && vk <= 0xA5 || vk == 0x5B || vk == 0x5C || vk == 0x10 || vk == 0x11 || vk == 0x12;
                if (!injecte && !estModif)
                {
                    if (msg == 0x100 || msg == 0x104) // KEYDOWN / SYSKEYDOWN
                    {
                        Raccourci r = EtatModificateurs();
                        r.Vk = vk;
                        if (Declencher(r)) { avalerTouches.Add(vk); return (IntPtr)1; }
                    }
                    else if ((msg == 0x101 || msg == 0x105) && avalerTouches.Remove(vk))
                        return (IntPtr)1;
                }
            }
            return CallNextHookEx(hClavier, code, w, l);
        }

        IntPtr Souris_(int code, IntPtr w, IntPtr l)
        {
            if (code >= 0)
            {
                var m = (MSLLHOOKSTRUCT)Marshal.PtrToStructure(l, typeof(MSLLHOOKSTRUCT));
                bool injecte = (m.flags & 0x1) != 0;
                int msg = w.ToInt32();
                if (!injecte)
                {
                    if (msg == 0x207) // WM_MBUTTONDOWN
                    {
                        Raccourci r = EtatModificateurs();
                        r.Souris = BoutonSouris.Milieu;
                        if (Declencher(r)) { avalerMilieu = true; return (IntPtr)1; }
                    }
                    else if (msg == 0x208 && avalerMilieu) { avalerMilieu = false; return (IntPtr)1; }
                    else if (msg == 0x20B) // WM_XBUTTONDOWN
                    {
                        Raccourci r = EtatModificateurs();
                        r.Souris = (m.mouseData >> 16) == 1 ? BoutonSouris.Lateral1 : BoutonSouris.Lateral2;
                        if (Declencher(r)) { avalerX = true; return (IntPtr)1; }
                    }
                    else if (msg == 0x20C && avalerX) { avalerX = false; return (IntPtr)1; }
                }
            }
            return CallNextHookEx(hSouris, code, w, l);
        }
    }
}
