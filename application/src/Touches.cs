// Noms de touches et de raccourcis.
// Accepte la syntaxe AutoHotkey de config.ini (^MButton, !MButton, +MButton,
// ^!v, #F2...) ET une syntaxe lisible (Ctrl+Clic molette, Ctrl+Alt+V, Maj+F2).
// Code PUR : teste par application/tests/Tests.cs.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace DrSanteAssistant
{
    public enum BoutonSouris { Aucun = 0, Milieu = 1, Lateral1 = 2, Lateral2 = 3 }

    public class Raccourci
    {
        public bool Ctrl, Alt, Maj, Win;
        public BoutonSouris Souris;  // Aucun => touche clavier
        public int Vk;               // code de touche virtuelle Windows

        public bool EstSouris { get { return Souris != BoutonSouris.Aucun; } }

        public string Cle()
        {
            return (Ctrl ? "C" : "") + (Alt ? "A" : "") + (Maj ? "M" : "") + (Win ? "W" : "") + "|" + (int)Souris + "|" + Vk;
        }

        public override string ToString()
        {
            var sb = new StringBuilder();
            if (Ctrl) sb.Append("Ctrl+");
            if (Alt) sb.Append("Alt+");
            if (Maj) sb.Append("Maj+");
            if (Win) sb.Append("Win+");
            sb.Append(EstSouris ? Touches.NomSouris(Souris) : Touches.NomTouche(Vk));
            return sb.ToString();
        }
    }

    public static class Touches
    {
        static readonly Dictionary<string, int> Noms = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
        {
            {"Tab", 0x09}, {"Entree", 0x0D}, {"Entrée", 0x0D}, {"Enter", 0x0D}, {"Echap", 0x1B}, {"Échap", 0x1B},
            {"Esc", 0x1B}, {"Escape", 0x1B}, {"Espace", 0x20}, {"Space", 0x20}, {"Retour", 0x08}, {"Backspace", 0x08},
            {"Suppr", 0x2E}, {"Delete", 0x2E}, {"Del", 0x2E}, {"Inser", 0x2D}, {"Insert", 0x2D},
            {"Debut", 0x24}, {"Début", 0x24}, {"Home", 0x24}, {"Fin", 0x23}, {"End", 0x23},
            {"PageHaut", 0x21}, {"PgUp", 0x21}, {"PageUp", 0x21}, {"PageBas", 0x22}, {"PgDn", 0x22}, {"PageDown", 0x22},
            {"Haut", 0x26}, {"Up", 0x26}, {"Bas", 0x28}, {"Down", 0x28}, {"Gauche", 0x25}, {"Left", 0x25}, {"Droite", 0x27}, {"Right", 0x27}
        };

        public static string NomSouris(BoutonSouris b)
        {
            switch (b)
            {
                case BoutonSouris.Milieu: return "Clic molette";
                case BoutonSouris.Lateral1: return "Bouton latéral 1";
                case BoutonSouris.Lateral2: return "Bouton latéral 2";
                default: return "";
            }
        }

        public static string NomTouche(int vk)
        {
            if (vk >= 0x41 && vk <= 0x5A || vk >= 0x30 && vk <= 0x39) return ((char)vk).ToString();
            if (vk >= 0x70 && vk <= 0x87) return "F" + (vk - 0x6F);
            foreach (var kv in Noms) if (kv.Value == vk) return kv.Key;
            return "0x" + vk.ToString("X2");
        }

        static bool Bouton(string nom, out BoutonSouris b)
        {
            string n = nom.ToLowerInvariant().Replace(" ", "").Replace("é", "e");
            b = BoutonSouris.Aucun;
            if (n == "mbutton" || n == "clicmolette" || n == "molette" || n == "clicmilieu") b = BoutonSouris.Milieu;
            else if (n == "xbutton1" || n == "boutonlateral1" || n == "precedent") b = BoutonSouris.Lateral1;
            else if (n == "xbutton2" || n == "boutonlateral2" || n == "suivant") b = BoutonSouris.Lateral2;
            return b != BoutonSouris.Aucun;
        }

        static bool Touche(string nom, out int vk)
        {
            vk = 0;
            if (nom.Length == 1)
            {
                char c = char.ToUpperInvariant(nom[0]);
                if (c >= 'A' && c <= 'Z' || c >= '0' && c <= '9') { vk = c; return true; }
                return false;
            }
            int f;
            if ((nom[0] == 'F' || nom[0] == 'f') && int.TryParse(nom.Substring(1), NumberStyles.None, CultureInfo.InvariantCulture, out f) && f >= 1 && f <= 24)
            { vk = 0x6F + f; return true; }
            return Noms.TryGetValue(nom, out vk);
        }

        // Analyse un raccourci ; null si invalide.
        public static Raccourci Analyser(string texte)
        {
            if (string.IsNullOrWhiteSpace(texte)) return null;
            string t = texte.Trim();
            var r = new Raccourci();

            if (t.IndexOf('+') > 0 && char.IsLetter(t[0]))
            {
                // Syntaxe lisible : Ctrl+Alt+V
                string[] parts = t.Split('+');
                for (int i = 0; i < parts.Length - 1; i++)
                {
                    string m = parts[i].Trim().ToLowerInvariant();
                    if (m == "ctrl" || m == "control" || m == "contrôle") r.Ctrl = true;
                    else if (m == "alt") r.Alt = true;
                    else if (m == "maj" || m == "shift") r.Maj = true;
                    else if (m == "win" || m == "windows") r.Win = true;
                    else return null;
                }
                t = parts[parts.Length - 1].Trim();
            }
            else
            {
                // Syntaxe AutoHotkey : ^ Ctrl, ! Alt, + Maj, # Win
                int i = 0;
                while (i < t.Length - 1 && "^!+#".IndexOf(t[i]) >= 0)
                {
                    if (t[i] == '^') r.Ctrl = true;
                    else if (t[i] == '!') r.Alt = true;
                    else if (t[i] == '+') r.Maj = true;
                    else r.Win = true;
                    i++;
                }
                t = t.Substring(i);
            }
            if (t.Length == 0) return null;
            BoutonSouris b;
            int vk;
            if (Bouton(t, out b)) r.Souris = b;
            else if (Touche(t, out vk)) r.Vk = vk;
            else return null;
            // Une lettre ou un chiffre (meme avec Maj) bloqueraient la frappe :
            // Ctrl, Alt ou Win exige.
            if (!r.EstSouris && !r.Ctrl && !r.Alt && !r.Win && r.Vk >= 0x30 && r.Vk <= 0x5A)
                return null;
            return r;
        }

        // Touche utilisable dans une etape "touche" (clavier uniquement)
        public static bool ToucheClavierValide(string nom)
        {
            Raccourci r = AnalyserTouche(nom);
            return r != null;
        }

        // Comme Analyser, mais une lettre seule est permise (etape de sequence)
        public static Raccourci AnalyserTouche(string nom)
        {
            if (string.IsNullOrWhiteSpace(nom)) return null;
            int vk;
            if (Touche(nom.Trim(), out vk)) return new Raccourci { Vk = vk };
            Raccourci r = Analyser(nom);
            return r != null && !r.EstSouris ? r : null;
        }
    }
}
