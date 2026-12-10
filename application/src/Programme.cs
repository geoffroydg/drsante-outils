// Dr Sante Assistant : application Windows autonome qui remplace progressivement
// scripts/DrSante.ahk. Icone pres de l'horloge, raccourcis globaux, collage
// dans Dr Sante pilote par parametrage.json.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Windows.Forms;

[assembly: AssemblyTitle("Dr Sante Assistant")]
[assembly: AssemblyProduct("Dr Sante outils")]
[assembly: AssemblyDescription("Heidi vers Dr Sante, sans AutoHotkey")]
[assembly: AssemblyVersion("0.1.0.0")]
[assembly: AssemblyFileVersion("0.1.0.0")]

namespace DrSanteAssistant
{
    static class Programme
    {
        public const string Titre = "Dr Santé Assistant";

        [STAThread]
        static void Main()
        {
            bool seul;
            using (var mutex = new Mutex(true, "DrSanteAssistant-instance-unique", out seul))
            {
                if (!seul)
                {
                    MessageBox.Show("Dr Santé Assistant est déjà lancé (icône près de l'horloge).", Titre, MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                if (Clavier.AutoHotkeyLance())
                {
                    MessageBox.Show("L'outil AutoHotkey (DrSante.ahk) est déjà lancé : les raccourcis se déclencheraient deux fois.\n\n"
                        + "Fermez-le d'abord (clic droit sur son icône près de l'horloge > Quitter), puis relancez Dr Santé Assistant.",
                        Titre, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
                Application.Run(new Appli());
            }
        }
    }

    // Fenetre invisible : proprietaire du menu, du presse-papiers et des actions.
    class Appli : Form
    {
        readonly string dossierExe = AppDomain.CurrentDomain.BaseDirectory;
        string dossierApp;              // dossier des outils (prompts, modeles, assets)
        Reglages reglages;
        Parametres param;
        string sourceParam;
        readonly NotifyIcon icone = new NotifyIcon();
        Crochets crochets;
        // Menu des documents : documents deja colles pour le presse-papiers courant
        string docsTexte = "";
        readonly HashSet<int> docsColles = new HashSet<int>();

        public Appli()
        {
            ShowInTaskbar = false;
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            Location = new Point(-32000, -32000);
            Size = new Size(1, 1);
            Opacity = 0;
            Text = Programme.Titre;

            dossierApp = TrouverDossierApp();
            ChargerTout(false);

            string ico = Path.Combine(dossierApp, "assets", "DrSante.ico");
            try { icone.Icon = File.Exists(ico) ? new Icon(ico) : SystemIcons.Application; } catch { icone.Icon = SystemIcons.Application; }
            icone.Text = Programme.Titre;
            icone.Visible = true;
            var menu = new ContextMenuStrip();
            menu.Items.Add("Copier le prompt Heidi", null, delegate { CopierPrompt(); });
            menu.Items.Add("Raccourcis actifs…", null, delegate { AfficherRaccourcis(); });
            menu.Items.Add("Inspecter la fenêtre Dr Santé (dans 5 s)", null, delegate { InspecterPlusTard(); });
            menu.Items.Add("Ouvrir le dossier des réglages", null, delegate { OuvrirReglages(); });
            menu.Items.Add("Recharger le paramétrage", null, delegate { ChargerTout(true); });
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("Quitter Dr Santé Assistant", null, delegate { Close(); });
            icone.ContextMenuStrip = menu;
            icone.DoubleClick += delegate { AfficherRaccourcis(); };

            crochets = new Crochets(this);
            ActiverRaccourcis();
            crochets.Demarrer();
            icone.ShowBalloonTip(3000, Programme.Titre, "Raccourcis actifs dans Dr Santé. Clic droit sur l'icône pour les options.", ToolTipIcon.Info);
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            if (crochets != null) crochets.Dispose();
            icone.Visible = false;
            icone.Dispose();
            base.OnFormClosed(e);
        }

        // Exe dans <outils>\application\ ou directement dans <outils>\
        string TrouverDossierApp()
        {
            foreach (string d in new[] { dossierExe, Path.GetFullPath(Path.Combine(dossierExe, "..")) })
                if (Directory.Exists(Path.Combine(d, "prompts")) || File.Exists(Path.Combine(d, "portable.txt")))
                    return d;
            return dossierExe;
        }

        void ChargerTout(bool avecMessage)
        {
            reglages = Reglages.Charger(dossierApp);
            // Parametrage du poste (dossier des reglages) prioritaire sur celui fourni
            string poste = Path.Combine(reglages.DossierReglages, "parametrage.json");
            string fourni = Path.Combine(dossierExe, "parametrage.json");
            Parametres p = null;
            string erreur = null;
            foreach (string f in new[] { poste, fourni })
            {
                if (!File.Exists(f)) continue;
                try { p = Parametres.ChargerFichier(f); sourceParam = f; break; }
                catch (Exception ex) { erreur = (erreur == null ? "" : erreur + "\n") + f + " :\n" + ex.Message; }
            }
            if (p == null)
            {
                MessageBox.Show("Paramétrage illisible ou absent :\n\n" + (erreur ?? fourni)
                    + "\n\nDr Santé Assistant ne peut pas fonctionner sans parametrage.json.", Programme.Titre, MessageBoxButtons.OK, MessageBoxIcon.Error);
                if (param == null) Environment.Exit(1);
                return;
            }
            if (erreur != null)
                MessageBox.Show("Paramétrage du poste ignoré (erreur) :\n\n" + erreur + "\n\nParamétrage utilisé : " + sourceParam,
                    Programme.Titre, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            param = p;
            if (crochets != null) ActiverRaccourcis();
            if (avecMessage) icone.ShowBalloonTip(2000, Programme.Titre, "Paramétrage rechargé : " + sourceParam, ToolTipIcon.Info);
        }

        // ---------------------------------------------------------------
        // Raccourcis : config.ini [raccourcis] prioritaire sur parametrage.json
        // ---------------------------------------------------------------
        readonly List<string> resumeRaccourcis = new List<string>();

        void ActiverRaccourcis()
        {
            var entrees = new List<Crochets.Entree>();
            var utilises = new Dictionary<string, string>();
            var erreurs = new StringBuilder();
            resumeRaccourcis.Clear();
            foreach (DefRaccourci d in param.Raccourcis)
            {
                string texte = reglages.Lire("raccourcis", d.Cle, d.Defaut);
                Raccourci r = Touches.Analyser(texte);
                if (r == null) { erreurs.AppendLine("- " + d.Nom + " : « " + texte + " » invalide"); r = Touches.Analyser(d.Defaut); }
                if (r != null && utilises.ContainsKey(r.Cle()))
                {
                    erreurs.AppendLine("- " + d.Nom + " : " + r + " déjà utilisé par « " + utilises[r.Cle()] + " »");
                    r = Touches.Analyser(d.Defaut);
                    if (r != null && utilises.ContainsKey(r.Cle())) r = null;
                }
                if (r == null) continue;
                utilises[r.Cle()] = d.Nom;
                DefRaccourci def = d;
                entrees.Add(new Crochets.Entree { Touche = r, DansDrSante = d.DansDrSante, Action = delegate { Executer(def); } });
                resumeRaccourcis.Add(r + " = " + d.Nom + (d.DansDrSante ? "" : " (partout)"));
            }
            crochets.Definir(entrees);
            if (erreurs.Length > 0)
                MessageBox.Show("Certains raccourcis ne sont pas utilisables :\n\n" + erreurs + "\nLes valeurs par défaut sont utilisées à la place.",
                    Programme.Titre, MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }

        void AfficherRaccourcis()
        {
            MessageBox.Show(string.Join("\n", resumeRaccourcis) + "\n\nParamétrage : " + sourceParam + "\nRéglages du poste : " + reglages.FichierConfig,
                Programme.Titre + " – raccourcis", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        void Executer(DefRaccourci d)
        {
            try
            {
                if (d.Action.StartsWith("scenario:")) Consultation(param.Scenarios[d.Action.Substring(9)]);
                else if (d.Action == "menu_documents") MenuDocuments();
                else if (d.Action == "vider_dossier_patient") ViderDossierPatient();
                else if (d.Action == "copier_prompt") CopierPrompt();
                else MessageBox.Show("Action inconnue : " + d.Action, Programme.Titre);
            }
            catch (Exception ex)
            {
                Clavier.Debloquer();
                MessageBox.Show("Erreur : " + ex.Message, Programme.Titre, MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        // ---------------------------------------------------------------
        // Moteur : execute une sequence d'etapes dans Dr Sante
        // ---------------------------------------------------------------
        void Coller(string texte)
        {
            if (string.IsNullOrEmpty(texte)) { Thread.Sleep(50); return; }
            Clavier.CopierPrive(Handle, Extraction.PreparerCollage(texte));
            Thread.Sleep(150);
            // SECURITE : jamais de donnees patient ailleurs que dans Dr Sante
            Clavier.VerifierDrSante();
            Clavier.Ctrl('V');
            Thread.Sleep(100);
        }

        void ExecuterEtapes(List<Etape> etapes, Func<string, string> valeur, bool justifierPermis)
        {
            foreach (Etape e in etapes)
            {
                switch (e.Type)
                {
                    case "coller":
                        Coller(valeur(e.Valeur));
                        if (e.Pause > 0) Thread.Sleep(e.Pause);
                        break;
                    case "touche":
                        Raccourci r = Touches.AnalyserTouche(e.Valeur);
                        for (int i = 0; i < e.Fois; i++)
                        {
                            Clavier.VerifierDrSante();
                            Clavier.Appuyer(r);
                            if (e.Pause > 0) Thread.Sleep(e.Pause);
                        }
                        break;
                    case "pause":
                        Thread.Sleep(Math.Max(0, Math.Min(e.Pause, 10000)));
                        break;
                    case "justifier":
                        // Tout selectionner, justifier (Ctrl+A, Ctrl+J), curseur en fin
                        if (!justifierPermis || !reglages.JustifierDocs) break;
                        Thread.Sleep(150);
                        Clavier.VerifierDrSante();
                        Clavier.Ctrl('A');
                        Thread.Sleep(80);
                        Clavier.Ctrl('J');
                        Thread.Sleep(60);
                        Clavier.CtrlTouche(0x23);
                        break;
                    case "champ":
                        Clavier.VerifierDrSante();
                        Inspecteur.Focaliser(Natif.GetForegroundWindow(), e.Valeur);
                        Thread.Sleep(Math.Max(e.Pause, 80));
                        break;
                }
            }
        }

        void MessageInterrompu(Exception ex)
        {
            if (ex is FenetreException)
                MessageBox.Show("Collage interrompu : la fenêtre Dr Santé n'était plus au premier plan"
                    + " (une autre fenêtre s'est ouverte ou a été cliquée).\n\nPar sécurité, rien d'autre n'a été collé."
                    + " Vérifiez le document, puis relancez le raccourci.", "Collage interrompu", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            else
                MessageBox.Show("Collage interrompu par une erreur :\n\n" + ex.Message, "Collage interrompu", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }

        // ---------------------------------------------------------------
        // Consultation (adulte / enfant...)
        // ---------------------------------------------------------------
        void Consultation(Scenario s)
        {
            Clavier.PreparerEnvoi(param.ToucheMs, param.RelacheMs);
            string heidi = Clavier.LirePressePapiers();
            if (s.Exiger.Any(b => !Extraction.Contient(heidi, b)))
            {
                Clavier.Debloquer(); // indispensable avant un message
                MessageBox.Show("Le presse-papiers ne contient pas une synthèse Heidi valide (bloc ["
                    + string.Join("]…[", s.Exiger) + "] introuvable).\n\nImport annulé : rien n'a été collé dans Dr Santé.\n\n"
                    + "Vérifiez que vous avez bien copié la synthèse complète depuis Heidi avant d'utiliser le raccourci.",
                    "Import annulé", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            List<string> connues = param.BalisesConnues();
            try
            {
                ExecuterEtapes(s.Etapes, v => Extraction.Section(heidi, v, connues), true);
            }
            catch (Exception ex)
            {
                Clavier.Debloquer();
                Clavier.CopierPrive(Handle, heidi);
                MessageInterrompu(ex);
                return;
            }
            finally { Clavier.Debloquer(); } // toujours redonner la main
            Clavier.CopierPrive(Handle, heidi);

            if (s.Etiquette && reglages.EtiquetteActive)
            {
                string etiquette = Extraction.Etiquette(heidi);
                if (etiquette == "")
                    icone.ShowBalloonTip(3000, Programme.Titre, "Pas d'étiquette carnet de santé dans la synthèse Heidi (prompt à jour ?).", ToolTipIcon.Info);
                else
                {
                    try { Etiquettes.CreerEtOuvrir(etiquette, reglages, dossierApp); }
                    catch (Exception ex)
                    {
                        MessageBox.Show("Étiquette non générée automatiquement.\n\nErreur : " + ex.Message
                            + "\n\nVérifiez dans config.ini : chemin du modèle LBX, chemin de ptedit54.exe, et que le SDK b-PAC est installé (fourni avec P-touch Editor).",
                            "Erreur étiquette", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    }
                }
            }
        }

        // ---------------------------------------------------------------
        // Menu de tous les documents (courriers, ordonnances, certificats...)
        // ---------------------------------------------------------------
        void MenuDocuments()
        {
            string heidi = Clavier.LirePressePapiers();
            List<Document> docs = Extraction.ListerDocuments(heidi, param);
            if (docs.Count == 0)
            {
                MessageBox.Show("Aucun document trouvé dans le presse-papiers ("
                    + string.Join(", ", param.Documents.Select(d => d.Libelle.ToLowerInvariant()).Distinct()) + ").\n\n"
                    + "Rien n'a été collé dans Dr Santé.\n\nVérifiez que vous avez copié la synthèse complète depuis Heidi,"
                    + " que Heidi a bien généré ces documents, et que le prompt Heidi est à jour.", "Import annulé", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            if (heidi != docsTexte) { docsTexte = heidi; docsColles.Clear(); }
            if (docs.Count == 1) { CollerDocument(docs[0], 0, heidi); return; }

            // Relache les modificateurs du raccourci sans bloquer la souris (menu)
            Clavier.PreparerEnvoi(param.ToucheMs, param.RelacheMs);
            Clavier.Debloquer();
            IntPtr fenetre = Natif.GetForegroundWindow();
            var menu = new ContextMenuStrip();
            for (int i = 0; i < docs.Count; i++)
            {
                int idx = i;
                string libelle = (i < 9 ? "&" + (i + 1) + "  " : "") + docs[i].Libelle.Replace("&", "&&");
                var item = new ToolStripMenuItem(libelle) { Checked = docsColles.Contains(i) };
                item.Click += delegate
                {
                    // Le menu ferme : retour dans la fenetre Dr Sante
                    Clavier.PremierPlan(fenetre);
                    var chrono = Stopwatch.StartNew();
                    while (Natif.GetForegroundWindow() != fenetre && chrono.ElapsedMilliseconds < 1000) Thread.Sleep(30);
                    CollerDocument(docs[idx], idx, heidi);
                };
                menu.Items.Add(item);
            }
            menu.Closed += delegate { BeginInvoke((Action)delegate { menu.Dispose(); }); };
            Show();
            Clavier.PremierPlan(Handle);
            menu.Show(Cursor.Position);
        }

        void CollerDocument(Document doc, int i, string heidi)
        {
            Clavier.PreparerEnvoi(param.ToucheMs, param.RelacheMs);
            List<string> connues = param.BalisesConnues();
            try
            {
                ExecuterEtapes(doc.Etapes, delegate(string v)
                {
                    if (v == "$texte") return doc.Texte;
                    if (v == "$titre") return doc.Titre ?? "";
                    if (v == "$sous_categorie") return doc.SousCategorie ?? "";
                    return Extraction.Section(heidi, v, connues);
                }, doc.Justifier);
            }
            catch (Exception ex)
            {
                Clavier.Debloquer();
                Clavier.CopierPrive(Handle, heidi);
                MessageInterrompu(ex);
                return;
            }
            finally { Clavier.Debloquer(); }
            docsColles.Add(i);
            Clavier.CopierPrive(Handle, heidi);
            List<string> manques = Extraction.ElementsManquants(doc.Texte);
            if (manques.Count > 0)
                MessageBox.Show("Document collé, mais un élément OBLIGATOIRE manque. Complétez-le AVANT de signer :\n\n- "
                    + string.Join("\n- ", manques), "Attention : élément obligatoire manquant", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }

        // ---------------------------------------------------------------
        // Vider DEFINITIVEMENT le dossier patient (garde-fous de docs/securite.md)
        // ---------------------------------------------------------------
        void ViderDossierPatient()
        {
            string res = DossierPatient.Vider(reglages.DossierPatient);
            if (res == null)
            {
                MessageBox.Show("Ce dossier n'est pas reconnu comme dossier patient :\n" + reglages.DossierPatient
                    + "\n\nPar sécurité, rien n'a été supprimé. Ouvrez « Dr Santé outils » puis « Modifier les réglages » pour choisir un dossier dédié.",
                    "Dossier patient", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            // Fin de consultation : presse-papiers vide aussi (jamais de donnees
            // d'un patient collees dans le dossier du suivant)
            if (res != "introuvable") Clavier.CopierPrive(Handle, "");
            icone.ShowBalloonTip(4000, "Dossier patient", res == "introuvable" ? "Dossier patient introuvable : rien n'a été supprimé." : res, ToolTipIcon.Info);
        }

        // ---------------------------------------------------------------
        void CopierPrompt()
        {
            foreach (string f in new[] { Path.Combine(dossierApp, "prompts", "heidi_consultation.txt"), Path.Combine(dossierExe, "prompts", "heidi_consultation.txt") })
            {
                if (!File.Exists(f)) continue;
                try
                {
                    string texte = Extraction.FiltrerPrompt(File.ReadAllText(f, Encoding.UTF8), reglages.EtiquetteActive);
                    Clipboard.SetText(texte, TextDataFormat.UnicodeText);
                    MessageBox.Show("Prompt Heidi copié (" + (reglages.EtiquetteActive ? "avec" : "sans") + " étiquette carnet de santé).\n\n"
                        + "Dans Heidi : ouvrez votre modèle, Ctrl+A puis Ctrl+V, et enregistrez.", Programme.Titre, MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
                catch (Exception ex) { MessageBox.Show("Copie impossible : " + ex.Message, Programme.Titre); }
                return;
            }
            MessageBox.Show("Prompt Heidi introuvable (dossier prompts).", Programme.Titre, MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }

        void OuvrirReglages()
        {
            try
            {
                Directory.CreateDirectory(reglages.DossierReglages);
                Process.Start("explorer.exe", "\"" + reglages.DossierReglages + "\"");
            }
            catch (Exception ex) { MessageBox.Show(ex.Message, Programme.Titre); }
        }

        void InspecterPlusTard()
        {
            if (!Inspecteur.Disponible) { MessageBox.Show("Inspection non disponible dans cette version.", Programme.Titre); return; }
            icone.ShowBalloonTip(4000, Programme.Titre, "Cliquez dans le champ voulu de Dr Santé : inspection dans 5 secondes.", ToolTipIcon.Info);
            var t = new System.Windows.Forms.Timer { Interval = 5000 };
            t.Tick += delegate
            {
                t.Stop(); t.Dispose();
                if (!Clavier.DrSanteActive()) { MessageBox.Show("Dr Santé n'était pas au premier plan : inspection annulée.", Programme.Titre); return; }
                try
                {
                    Directory.CreateDirectory(reglages.DossierReglages);
                    string f = Inspecteur.Inspecter(Natif.GetForegroundWindow(), Path.Combine(reglages.DossierReglages, "inspection_drsante.txt"));
                    Process.Start("notepad.exe", "\"" + f + "\"");
                }
                catch (Exception ex) { MessageBox.Show("Inspection impossible : " + ex.Message, Programme.Titre); }
            };
            t.Start();
        }
    }
}
