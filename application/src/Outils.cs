// Etiquette carnet de sante (Brother b-PAC) et vidage du dossier patient.
// Memes garde-fous que la version AutoHotkey (docs/securite.md).
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;

namespace DrSanteAssistant
{
    public static class Etiquettes
    {
        static string Dossier { get { return Path.Combine(Path.GetTempPath(), "EtiquettesDrSante"); } }

        static object Appel(object o, string methode, params object[] args)
        {
            return o.GetType().InvokeMember(methode, BindingFlags.InvokeMethod, null, o, args);
        }

        public static void CreerEtOuvrir(string texte, Reglages r, string dossierApp)
        {
            string lbx = r.Lire("etiquette", "lbx", "");
            if (lbx == "" || !File.Exists(lbx)) lbx = Path.Combine(dossierApp, "modeles", "etiquette", "ModeleCarnetSante.lbx");
            string ptedit = r.Lire("etiquette", "ptedit", @"C:\Program Files (x86)\Brother\Ptedit54\ptedit54.exe");

            Type t = Type.GetTypeFromProgID("bpac.Document") ?? Type.GetTypeFromProgID("BrssCom.Document");
            if (t == null) throw new Exception("Impossible de créer l'objet b-PAC (SDK non installé ou non enregistré).");
            object doc = Activator.CreateInstance(t);
            string fichier;
            try
            {
                if (!lbx.EndsWith(".lbx", StringComparison.OrdinalIgnoreCase) || !File.Exists(lbx))
                    throw new Exception("Modèle d'étiquette introuvable ou invalide : " + lbx);
                if (!Convert.ToBoolean(Appel(doc, "Open", lbx)))
                    throw new Exception("Impossible d'ouvrir le modèle : " + lbx);
                bool ecrit = false;
                foreach (int i in new[] { 0, 1 })
                {
                    try { ecrit = Convert.ToBoolean(Appel(doc, "SetText", i, texte)); } catch { ecrit = false; }
                    if (ecrit) break;
                }
                if (!ecrit) throw new Exception("L'écriture du texte a échoué : vérifiez qu'il y a exactement UNE zone de texte sur l'étiquette dans P-touch Editor.");
                Directory.CreateDirectory(Dossier);
                fichier = Path.Combine(Dossier, "Etiquette_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".lbx");
                Appel(doc, "SaveAs", 1, fichier);
            }
            finally { try { Appel(doc, "Close"); } catch { } }

            Purger();
            // SECURITE : n'executer que P-touch Editor installe dans Program Files
            if (!PteditValide(ptedit))
                throw new Exception("Chemin de P-touch Editor refusé (doit être ptedit*.exe dans Program Files) : " + ptedit);
            Process.Start(ptedit, "\"" + fichier + "\"");
        }

        public static bool PteditValide(string chemin)
        {
            if (string.IsNullOrEmpty(chemin) || chemin.Contains("..") || !File.Exists(chemin)) return false;
            if (!Regex.IsMatch(Path.GetFileName(chemin), @"^ptedit\d*\.exe$", RegexOptions.IgnoreCase)) return false;
            foreach (string b in new[] { Environment.GetEnvironmentVariable("ProgramFiles"), Environment.GetEnvironmentVariable("ProgramFiles(x86)") })
                if (!string.IsNullOrEmpty(b) && chemin.StartsWith(b.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        // Etiquettes temporaires (donnees patient) supprimees apres 12 h
        public static void Purger()
        {
            try
            {
                if (!Directory.Exists(Dossier)) return;
                foreach (string f in Directory.GetFiles(Dossier, "Etiquette_*.lbx"))
                    if ((DateTime.Now - File.GetLastWriteTime(f)).TotalHours >= 12)
                        try { File.Delete(f); } catch { }
            }
            catch { }
        }
    }

    public static class DossierPatient
    {
        public const string Marqueur = ".dossier_patient_drsante"; // pose par l'installation

        // SECURITE : dossiers jamais vides, quel que soit config.ini
        public static bool Sensible(string dossier)
        {
            string d = Path.GetFullPath(dossier).TrimEnd('\\', '/');
            if (d.Length <= 3) return true; // racine de disque
            var interdits = new[]
            {
                Environment.SpecialFolder.UserProfile, Environment.SpecialFolder.Desktop, Environment.SpecialFolder.DesktopDirectory,
                Environment.SpecialFolder.MyDocuments, Environment.SpecialFolder.Windows, Environment.SpecialFolder.ProgramFiles,
                Environment.SpecialFolder.ProgramFilesX86, Environment.SpecialFolder.ApplicationData, Environment.SpecialFolder.LocalApplicationData,
                Environment.SpecialFolder.System
            };
            foreach (var s in interdits)
            {
                string p = Environment.GetFolderPath(s);
                if (!string.IsNullOrEmpty(p) && string.Equals(p.TrimEnd('\\', '/'), d, StringComparison.OrdinalIgnoreCase)) return true;
            }
            string tele = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
            return string.Equals(tele, d, StringComparison.OrdinalIgnoreCase);
        }

        // null = refuse (pas un dossier patient) ; "introuvable" ; sinon message de bilan
        public static string Vider(string dossier)
        {
            if (!Directory.Exists(dossier)) return "introuvable";
            if (Sensible(dossier) || !File.Exists(Path.Combine(dossier, Marqueur))) return null;

            int nb = Directory.GetFiles(dossier, "*", SearchOption.AllDirectories)
                .Count(f => !string.Equals(Path.GetFileName(f), Marqueur, StringComparison.OrdinalIgnoreCase));
            int echecs = 0;
            foreach (string f in Directory.GetFiles(dossier))
            {
                if (string.Equals(Path.GetFileName(f), Marqueur, StringComparison.OrdinalIgnoreCase)) continue;
                try { File.SetAttributes(f, FileAttributes.Normal); File.Delete(f); } catch { echecs++; }
            }
            foreach (string d in Directory.GetDirectories(dossier))
            {
                try { Directory.Delete(d, true); } catch { echecs++; }
            }
            return echecs > 0
                ? "ATTENTION : " + echecs + " élément(s) non supprimé(s) (fichier ouvert ?). Fermez-le puis recommencez."
                : "Dossier vidé : " + nb + " fichier(s) supprimé(s) définitivement.";
        }
    }
}
