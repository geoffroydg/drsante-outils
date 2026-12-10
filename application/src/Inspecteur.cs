// Inspection de la fenetre Dr Sante par l'accessibilite Windows (UI Automation),
// sans modifier ni decompiler Dr Sante : liste des champs (type, identifiant)
// pour remplacer a terme les "N x Tab" par l'etape { "champ": "<identifiant>" }.
// Compile avec /define:UIA (references UIAutomationClient / UIAutomationTypes).
using System;
using System.IO;
using System.Text;
#if UIA
using System.Windows.Automation;
#endif

namespace DrSanteAssistant
{
    public static class Inspecteur
    {
#if UIA
        // Types dont le nom est un libelle d'interface (jamais une saisie patient)
        static bool NomSur(ControlType t)
        {
            return t == ControlType.Button || t == ControlType.TabItem || t == ControlType.MenuItem
                || t == ControlType.Group || t == ControlType.HeaderItem || t == ControlType.CheckBox
                || t == ControlType.RadioButton || t == ControlType.Tab || t == ControlType.Menu;
        }

        public static string Inspecter(IntPtr fenetre, string fichier)
        {
            AutomationElement racine = AutomationElement.FromHandle(fenetre);
            AutomationElement focus = null;
            try { focus = AutomationElement.FocusedElement; } catch { }
            var sb = new StringBuilder();
            sb.AppendLine("Inspection de la fenetre Dr Sante - " + DateTime.Now.ToString("yyyy-MM-dd HH:mm"));
            sb.AppendLine("SANS DONNEE PATIENT : seuls les libelles des boutons/onglets sont notes, jamais le contenu des champs.");
            sb.AppendLine("Format : [ordre de tabulation] Type | identifiant (AutomationId) | classe | libelle");
            sb.AppendLine("Champ qui avait le curseur : ligne marquee <== CURSEUR");
            sb.AppendLine();
            int n = 0, ordreTab = 0;
            Parcourir(TreeWalker.ControlViewWalker, racine, focus, 0, sb, ref n, ref ordreTab);
            File.WriteAllText(fichier, sb.ToString(), new UTF8Encoding(true));
            return fichier;
        }

        static void Parcourir(TreeWalker w, AutomationElement e, AutomationElement focus, int prof, StringBuilder sb, ref int n, ref int ordreTab)
        {
            if (e == null || prof > 25 || n > 5000) return;
            n++;
            try
            {
                var c = e.Current;
                bool tab = c.IsKeyboardFocusable;
                string nom = NomSur(c.ControlType) ? (c.Name ?? "") : "";
                if (nom.Length > 40) nom = nom.Substring(0, 40);
                sb.Append(new string(' ', prof * 2))
                  .Append(tab ? "[" + (++ordreTab) + "] " : "")
                  .Append(c.ControlType.ProgrammaticName.Replace("ControlType.", ""))
                  .Append(" | ").Append(c.AutomationId)
                  .Append(" | ").Append(c.ClassName)
                  .Append(nom != "" ? " | " + nom : "");
                if (focus != null && Automation.Compare(e, focus)) sb.Append("   <== CURSEUR");
                sb.AppendLine();
            }
            catch (ElementNotAvailableException) { return; }
            for (AutomationElement f = w.GetFirstChild(e); f != null; f = w.GetNextSibling(f))
                Parcourir(w, f, focus, prof + 1, sb, ref n, ref ordreTab);
        }

        // Etape { "champ": "..." } : place le curseur dans le champ (AutomationId, sinon libelle)
        public static void Focaliser(IntPtr fenetre, string identifiant)
        {
            AutomationElement racine = AutomationElement.FromHandle(fenetre);
            AutomationElement e = racine.FindFirst(TreeScope.Descendants,
                new PropertyCondition(AutomationElement.AutomationIdProperty, identifiant));
            if (e == null)
                e = racine.FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.NameProperty, identifiant));
            if (e == null) throw new Exception("Champ introuvable dans Dr Santé : \"" + identifiant + "\" (voir « Inspecter la fenêtre Dr Santé »).");
            e.SetFocus();
        }

        public static bool Disponible { get { return true; } }
#else
        public static string Inspecter(IntPtr fenetre, string fichier) { throw new NotSupportedException("Inspection non disponible dans cette version."); }
        public static void Focaliser(IntPtr fenetre, string identifiant) { throw new NotSupportedException("Etape \"champ\" non disponible dans cette version."); }
        public static bool Disponible { get { return false; } }
#endif
    }
}
