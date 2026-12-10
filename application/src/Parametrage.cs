// Parametrage de l'application :
//  - parametrage.json : CE QUE FAIT l'outil (balises, documents, sequences de
//    collage, raccourcis par defaut). Fichier fourni a cote de l'exe ; un
//    fichier du meme nom dans le dossier des reglages le remplace (poste).
//  - config.ini (UTF-16, deja utilise par la version AutoHotkey) : reglages du
//    poste (dossier patient, etiquette, justification, raccourcis choisis).
// Code PUR (sans Windows Forms) : teste par application/tests/Tests.cs.
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Web.Script.Serialization;

namespace DrSanteAssistant
{
    // Une etape d'une sequence de collage dans Dr Sante.
    public class Etape
    {
        public string Type;    // coller | touche | pause | justifier | champ
        public string Valeur;  // coller : champ ou $texte/$titre/$sous_categorie ; touche : nom ; champ : identifiant
        public int Fois = 1;   // touche : nombre de repetitions
        public int Pause;      // pause (ms) apres chaque repetition / duree de "pause"

        public override string ToString() { return Type + ":" + Valeur + "x" + Fois + "/" + Pause; }
    }

    public class DefDocument
    {
        public string Balise;
        public string Type = "texte";   // courrier | ordonnance | certificat | imagerie | texte
        public string Libelle;
        public string Defaut;           // titre / sous-categorie par defaut (ordonnances)
        public bool Justifier;
        public List<Etape> Etapes;      // facultatif : remplace la sequence par defaut
    }

    public class DefRaccourci
    {
        public string Cle;              // nom dans config.ini [raccourcis]
        public string Nom;
        public string Defaut;           // syntaxe AutoHotkey (^MButton) ou lisible (Ctrl+Clic molette)
        public string Action;           // scenario:<nom> | menu_documents | vider_dossier_patient | copier_prompt
        public bool DansDrSante = true; // actif seulement quand Dr Sante est au premier plan
    }

    public class Scenario
    {
        public string Nom;
        public List<string> Exiger = new List<string>();
        public bool Etiquette;          // imprimer l'etiquette carnet de sante (si activee sur le poste)
        public List<Etape> Etapes = new List<Etape>();
    }

    public class Macros
    {
        public string CourrierPrefixe = "Je vous adresse {CivilitePatient} {NomPatient} {PrenomPatient}, né(e) le {DateNaissancePatient}, agé(e) de {AgePatient} ";
        public string Antecedents = "{ListePathologiesAntecedents}";
        public string Traitements = "{ListeCompleteTraitements}";
        public string CertificatIdentite = "{NomPrenomPatient}, né(e) le {DateNaissancePatient},";
    }

    public class Parametres
    {
        public int Version = 1;
        public int ToucheMs = 30, RelacheMs = 20;
        public List<DefRaccourci> Raccourcis = new List<DefRaccourci>();
        public Dictionary<string, Scenario> Scenarios = new Dictionary<string, Scenario>(StringComparer.OrdinalIgnoreCase);
        public List<DefDocument> Documents = new List<DefDocument>();
        public List<Etape> EtapesOrdonnance = new List<Etape>();
        public List<Etape> EtapesTexte = new List<Etape>();
        public Macros Macros = new Macros();

        // Toutes les balises connues : fin d'un champ de consultation.
        public List<string> BalisesConnues()
        {
            var b = new List<string> { "DRSANTE", "FIN_DRSANTE" };
            foreach (Scenario s in Scenarios.Values)
            {
                b.AddRange(s.Exiger);
                b.AddRange(s.Etapes.Where(e => e.Type == "coller" && !e.Valeur.StartsWith("$")).Select(e => e.Valeur));
            }
            foreach (DefDocument d in Documents) { b.Add(d.Balise); b.Add("FIN_" + d.Balise); }
            return b.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        }

        // ---------------------------------------------------------------
        // Lecture du JSON
        // ---------------------------------------------------------------
        public static Parametres Charger(string json)
        {
            var ser = new JavaScriptSerializer();
            var racine = ser.DeserializeObject(json) as Dictionary<string, object>;
            if (racine == null) throw new FormatException("parametrage.json : objet JSON attendu.");
            var p = new Parametres();
            p.Version = Entier(racine, "version", 1);

            var del = Objet(racine, "delais");
            if (del != null)
            {
                p.ToucheMs = Entier(del, "touche_ms", p.ToucheMs);
                p.RelacheMs = Entier(del, "relache_ms", p.RelacheMs);
            }

            foreach (var r in Liste(racine, "raccourcis").OfType<Dictionary<string, object>>())
            {
                p.Raccourcis.Add(new DefRaccourci
                {
                    Cle = Texte(r, "cle", null) ?? Erreur<string>("raccourci sans \"cle\""),
                    Nom = Texte(r, "nom", Texte(r, "cle", "")),
                    Defaut = Texte(r, "defaut", ""),
                    Action = Texte(r, "action", null) ?? Erreur<string>("raccourci sans \"action\""),
                    DansDrSante = Booleen(r, "dans_drsante", true)
                });
            }

            var sc = Objet(racine, "scenarios");
            if (sc != null)
                foreach (var kv in sc)
                {
                    var o = kv.Value as Dictionary<string, object>;
                    if (o == null) continue;
                    var s = new Scenario { Nom = kv.Key, Etiquette = Booleen(o, "etiquette", false) };
                    s.Exiger.AddRange(Liste(o, "exiger").Select(x => Convert.ToString(x)));
                    s.Etapes = Etapes(Liste(o, "etapes"), "scenario " + kv.Key);
                    p.Scenarios[kv.Key] = s;
                }

            foreach (var d in Liste(racine, "documents").OfType<Dictionary<string, object>>())
            {
                var def = new DefDocument
                {
                    Balise = Texte(d, "balise", null) ?? Erreur<string>("document sans \"balise\""),
                    Type = Texte(d, "type", "texte").ToLowerInvariant(),
                    Justifier = Booleen(d, "justifier", false)
                };
                def.Libelle = Texte(d, "libelle", def.Balise);
                def.Defaut = Texte(d, "defaut", def.Libelle);
                if (d.ContainsKey("etapes")) def.Etapes = Etapes(Liste(d, "etapes"), "document " + def.Balise);
                if (!new[] { "courrier", "ordonnance", "certificat", "imagerie", "texte" }.Contains(def.Type))
                    throw new FormatException("document " + def.Balise + " : type inconnu \"" + def.Type + "\".");
                p.Documents.Add(def);
            }

            p.EtapesOrdonnance = Etapes(Liste(racine, "etapes_ordonnance"), "etapes_ordonnance");
            p.EtapesTexte = Etapes(Liste(racine, "etapes_texte"), "etapes_texte");
            if (p.EtapesTexte.Count == 0)
                p.EtapesTexte = new List<Etape> { new Etape { Type = "coller", Valeur = "$texte" }, new Etape { Type = "justifier" } };

            var m = Objet(racine, "macros");
            if (m != null)
            {
                p.Macros.CourrierPrefixe = Texte(m, "courrier_prefixe", p.Macros.CourrierPrefixe);
                p.Macros.Antecedents = Texte(m, "antecedents", p.Macros.Antecedents);
                p.Macros.Traitements = Texte(m, "traitements", p.Macros.Traitements);
                p.Macros.CertificatIdentite = Texte(m, "certificat_identite", p.Macros.CertificatIdentite);
            }

            foreach (DefRaccourci r in p.Raccourcis)
                if (r.Action.StartsWith("scenario:") && !p.Scenarios.ContainsKey(r.Action.Substring(9)))
                    throw new FormatException("raccourci " + r.Cle + " : scenario inconnu \"" + r.Action.Substring(9) + "\".");
            return p;
        }

        public static Parametres ChargerFichier(string chemin)
        {
            return Charger(File.ReadAllText(chemin, Encoding.UTF8));
        }

        static readonly string[] TypesEtape = { "coller", "touche", "pause", "justifier", "champ" };

        static List<Etape> Etapes(IEnumerable<object> liste, string ou)
        {
            var res = new List<Etape>();
            int n = 0;
            foreach (object x in liste)
            {
                n++;
                var o = x as Dictionary<string, object>;
                if (o == null) throw new FormatException(ou + ", etape " + n + " : objet attendu.");
                string type = TypesEtape.FirstOrDefault(o.ContainsKey);
                if (type == null) throw new FormatException(ou + ", etape " + n + " : action inconnue (coller, touche, pause, justifier ou champ).");
                var e = new Etape { Type = type, Fois = Entier(o, "fois", 1), Pause = Entier(o, "pause", 0) };
                if (type == "pause") e.Pause = Entier(o, "pause", 0);
                else if (type != "justifier") e.Valeur = Convert.ToString(o[type]);
                if (type == "touche" && !Touches.ToucheClavierValide(e.Valeur))
                    throw new FormatException(ou + ", etape " + n + " : touche inconnue \"" + e.Valeur + "\".");
                if (e.Fois < 1 || e.Fois > 200) throw new FormatException(ou + ", etape " + n + " : \"fois\" doit etre entre 1 et 200.");
                res.Add(e);
            }
            return res;
        }

        static T Erreur<T>(string msg) { throw new FormatException("parametrage.json : " + msg + "."); }
        static Dictionary<string, object> Objet(Dictionary<string, object> o, string k)
        { object v; return o.TryGetValue(k, out v) ? v as Dictionary<string, object> : null; }
        static IEnumerable<object> Liste(Dictionary<string, object> o, string k)
        { object v; return o.TryGetValue(k, out v) && v is IEnumerable && !(v is string) ? ((IEnumerable)v).Cast<object>() : Enumerable.Empty<object>(); }
        static string Texte(Dictionary<string, object> o, string k, string def)
        { object v; return o.TryGetValue(k, out v) && v != null ? Convert.ToString(v) : def; }
        static int Entier(Dictionary<string, object> o, string k, int def)
        { object v; return o.TryGetValue(k, out v) && v != null ? Convert.ToInt32(v) : def; }
        static bool Booleen(Dictionary<string, object> o, string k, bool def)
        { object v; return o.TryGetValue(k, out v) && v is bool ? (bool)v : def; }
    }

    // ---------------------------------------------------------------
    // config.ini (UTF-16) : lecture seule, meme fichier que la version AHK
    // ---------------------------------------------------------------
    public class Reglages
    {
        public string DossierReglages;
        public string FichierConfig;
        readonly Dictionary<string, Dictionary<string, string>> ini =
            new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);

        public static Reglages Charger(string dossierApplication)
        {
            var r = new Reglages();
            bool portable = File.Exists(Path.Combine(dossierApplication, "portable.txt"));
            r.DossierReglages = portable
                ? Path.Combine(dossierApplication, "reglages")
                : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "DrSanteOutils");
            r.FichierConfig = Path.Combine(r.DossierReglages, "config.ini");
            if (File.Exists(r.FichierConfig))
                r.Lire(File.ReadAllText(r.FichierConfig)); // BOM UTF-16 detecte automatiquement
            return r;
        }

        public void Lire(string contenu)
        {
            string section = "";
            foreach (string brut in contenu.Split('\n'))
            {
                string l = brut.Trim();
                if (l.Length == 0 || l[0] == ';' || l[0] == '#') continue;
                if (l.StartsWith("[") && l.EndsWith("]")) { section = l.Substring(1, l.Length - 2).Trim(); continue; }
                int eg = l.IndexOf('=');
                if (eg <= 0) continue;
                if (!ini.ContainsKey(section)) ini[section] = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                ini[section][l.Substring(0, eg).Trim()] = l.Substring(eg + 1).Trim();
            }
        }

        public string Lire(string section, string cle, string defaut)
        {
            Dictionary<string, string> s;
            string v;
            return ini.TryGetValue(section, out s) && s.TryGetValue(cle, out v) && v != "" ? v : defaut;
        }

        public string DossierPatient
        {
            get { return Lire("general", "dossier_patient", Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Documents", "Dossier patient")); }
        }
        public bool EtiquetteActive { get { return Lire("general", "etiquette", "0") == "1"; } }
        public bool JustifierDocs { get { return Lire("general", "justifier", "1") != "0"; } }
    }
}
