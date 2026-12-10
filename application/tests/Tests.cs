// Tests de la logique pure (extraction, parametrage, raccourcis).
// Exemple de synthese FICTIF : aucune donnee patient.
// Windows : csc /r:System.Web.Extensions.dll src\Extraction.cs src\Parametrage.cs src\Touches.cs tests\Tests.cs
// Linux   : mcs -langversion:5 -r:System.Web.Extensions.dll ... puis mono Tests.exe
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DrSanteAssistant;

static class Tests
{
    static int echecs = 0, total = 0;

    static void Egal(string attendu, string obtenu, string nom)
    {
        total++;
        if (attendu == obtenu) return;
        echecs++;
        Console.WriteLine("ECHEC " + nom + "\n  attendu : [" + attendu + "]\n  obtenu  : [" + obtenu + "]");
    }

    static void Vrai(bool v, string nom) { Egal("True", v.ToString(), nom); }

    const string Synthese =
        "Bloc clinique...\r\n" +
        "[ETIQUETTE CARNET DE SANTÉ]\r\n" +
        "01/01/2026 / **2 ans** / Taille : 85\r\n" +
        "**Conclusion : examen normal**\r\n" +
        "[DRSANTE]\r\n\r\n" +
        "[ANAMNESE]\r\n1. Toux : depuis 3 jours\r\n\r\n" +
        "[EXAMEN]\r\n1. Toux : **auscultation** normale\r\n\r\n" +
        "[DIAGNOSTIC]\r\nRHINOPHARYNGITE\r\n\r\n" +
        "[SYNTHESE]\r\n1. Toux : {{AuteurNomLong}} surveillance\r\n\r\n" +
        "[TAILLE]\r\n\r\n" +
        "[POIDS]\r\n12\r\n\r\n" +
        "[SATURATION]\r\n98\r\n" +
        "[PAS]\r\n[PAD]\r\n" +
        "[FC]\r\n110\r\n" +
        "[TEMPERATURE]\r\n38,2\r\n" +
        "[PERIMETRE_CRANIEN]\r\n48\r\n" +
        "[FIN_DRSANTE]\r\n\r\n" +
        "[COURRIER]\r\nCARDIOLOGIE\r\n\r\nChère Consœur, Cher Confrère,\r\n\r\nJe vous adresse Mme X\r\nqui présente une dyspnée.\r\n\r\n" +
        "Ses antécédents sont marqués par:\r\n\r\nSes traitements habituels sont:\r\n- KARDEGIC 75\r\n\r\n{AuteurNomLong}\r\n[FIN_COURRIER]\r\n---DOC---\r\n" +
        "[KINE]\r\nSOUS-CATÉGORIE : Rééducation\r\nTITRE : Kiné lombaire\r\n**15 séances**\r\n[FIN_KINE]\r\n---DOC---\r\n" +
        "[IMAGERIE]\r\nRADIOGRAPHIE\r\nTITRE : Radiographie du poignet gauche\r\n- Radiographie du poignet\r\n[FIN_IMAGERIE]\r\n---DOC---\r\n" +
        "[CERTIFICAT]\r\nSPORT — ABSENCE DE CONTRE-INDICATION\r\nJe soussigné certifie avoir examiné\r\n@IDENTITE@\r\net n'avoir pas constaté\r\nDurée : [À COMPLÉTER : durée]\r\n[FIN_CERTIFICAT]\r\n---DOC---\r\n" +
        "[CERTIFICAT]\r\nEPS — INAPTITUDE\r\nTexte EPS\r\n" + // fermeture oubliee
        "[PSY]\r\nOrientation **psy**\r\n[FIN_PSY]\r\n";

    static void Main(string[] args)
    {
        string dossier = args.Length > 0 ? args[0] : ".";
        Parametres p = Parametres.ChargerFichier(Path.Combine(dossier, "parametrage.json"));
        List<string> connues = p.BalisesConnues();

        // --- Champs de consultation
        Egal("1. Toux : depuis 3 jours", Extraction.Section(Synthese, "ANAMNESE", connues), "anamnese");
        Egal("RHINOPHARYNGITE", Extraction.Section(Synthese, "DIAGNOSTIC", connues), "diagnostic");
        Egal("", Extraction.Section(Synthese, "TAILLE", connues), "taille vide");
        Egal("12", Extraction.Section(Synthese, "POIDS", connues), "poids");
        Egal("", Extraction.Section(Synthese, "PAS", connues), "pas vide suivi d'une balise");
        Egal("48", Extraction.Section(Synthese, "PERIMETRE_CRANIEN", connues), "pc avant FIN_DRSANTE");
        Egal("1. Toux : auscultation normale", Extraction.PreparerCollage(Extraction.Section(Synthese, "EXAMEN", connues)), "gras retire");
        Egal("1. Toux : {AuteurNomLong} surveillance", Extraction.PreparerCollage(Extraction.Section(Synthese, "SYNTHESE", connues)), "macro doublee");
        Vrai(Extraction.Contient(Synthese, "PERIMETRE_CRANIEN"), "exiger");

        // --- Etiquette
        Egal("01/01/2026 / 2 ans / Taille : 85\r\nConclusion : examen normal", Extraction.Etiquette(Synthese), "etiquette");

        // --- Documents
        List<Document> docs = Extraction.ListerDocuments(Synthese, p);
        Egal("Courrier — CARDIOLOGIE|Kiné — Kiné lombaire|Psychologue (Mon soutien psy)|Certificat 1/2 — SPORT — ABSENCE DE CONTRE-INDICATION|Certificat 2/2 — EPS — INAPTITUDE|Imagerie — Radiographie du poignet gauche",
            string.Join("|", docs.Select(d => d.Libelle)), "liste des documents");
        Document c = docs[0];
        Vrai(c.Texte.Contains("Chère Consœur, Cher Confrère,\r\n\r\nJe vous adresse {CivilitePatient} {NomPatient} {PrenomPatient}, né(e) le {DateNaissancePatient}, agé(e) de {AgePatient} qui présente une dyspnée."), "courrier : identite inseree, phrase de Heidi retiree");
        Vrai(c.Texte.Contains("Ses antécédents sont marqués par:\r\n{ListePathologiesAntecedents}\r\n\r\nSes traitements"), "courrier : macro antecedents");
        Vrai(c.Texte.Contains("- KARDEGIC 75"), "courrier : traitements gardes");
        Vrai(c.Justifier, "courrier justifie");
        Document k = docs[1];
        Egal("Rééducation", k.SousCategorie, "kine sous-categorie");
        Egal("Kiné lombaire", k.Titre, "kine titre");
        Egal("15 séances", k.Texte, "kine texte");
        Vrai(!k.Justifier && k.Etapes == p.EtapesOrdonnance, "kine : etapes ordonnance");
        Document cert = docs[3];
        Egal("Je soussigné certifie avoir examiné {NomPrenomPatient}, né(e) le {DateNaissancePatient}, et n'avoir pas constaté\r\nDurée : [À COMPLÉTER : durée]", cert.Texte, "certificat identite fondue");
        Egal("Texte EPS", docs[4].Texte, "certificat sans fermeture");
        Document img = docs[5];
        Egal("Radiographie", img.SousCategorie, "imagerie sous-categorie = modalite");
        Egal("- Radiographie du poignet", img.Texte, "imagerie texte");
        Egal("Orientation psy", docs[2].Texte, "psy");

        // --- Elements obligatoires
        List<string> m = Extraction.ElementsManquants(cert.Texte);
        Egal("1", m.Count.ToString(), "un element manquant");
        Vrai(m[0].StartsWith("durée manquant(e)"), "element manquant : duree");
        Egal("0", Extraction.ElementsManquants(c.Texte).Count.ToString(), "courrier complet");

        // --- Prompt : bloc etiquette
        string prompt = "A\n#@ETIQUETTE_DEBUT\nE\n#@ETIQUETTE_FIN\nB";
        Egal("A\r\nB", Extraction.FiltrerPrompt(prompt, false), "prompt sans etiquette");
        Egal("A\r\nE\r\nB", Extraction.FiltrerPrompt(prompt, true), "prompt avec etiquette");

        // --- Raccourcis
        Egal("Ctrl+Clic molette", Touches.Analyser("^MButton").ToString(), "ahk ^MButton");
        Egal("Alt+Clic molette", Touches.Analyser("!MButton").ToString(), "ahk !MButton");
        Egal("Maj+Clic molette", Touches.Analyser("+MButton").ToString(), "ahk +MButton");
        Egal("Ctrl+Alt+V", Touches.Analyser("^!v").ToString(), "ahk ^!v");
        Egal("Ctrl+Alt+V", Touches.Analyser("Ctrl+Alt+V").ToString(), "lisible");
        Egal("Maj+F2", Touches.Analyser("Maj+F2").ToString(), "lisible F2");
        Egal("F9", Touches.Analyser("F9").ToString(), "F9 seul");
        Egal("Win+Bouton latéral 1", Touches.Analyser("#XButton1").ToString(), "bouton lateral");
        Vrai(Touches.Analyser("v") == null, "lettre seule refusee");
        Vrai(Touches.Analyser("+v") == null, "Maj+lettre refusee");
        Vrai(Touches.Analyser("Truc+V") == null, "modificateur inconnu");
        Egal(Touches.Analyser("^MButton").Cle(), Touches.Analyser("Ctrl+Clic molette").Cle(), "meme raccourci, deux syntaxes");
        Vrai(Touches.ToucheClavierValide("Tab") && Touches.ToucheClavierValide("Ctrl+A") && !Touches.ToucheClavierValide("Clic molette"), "touches d'etape");

        // --- Parametrage : erreurs lisibles
        try { Parametres.Charger("{\"scenarios\":{\"x\":{\"etapes\":[{\"touche\":\"Truc\"}]}}}"); Vrai(false, "touche inconnue refusee"); }
        catch (FormatException e) { Vrai(e.Message.Contains("touche inconnue"), "touche inconnue refusee"); }
        try { Parametres.Charger("{\"raccourcis\":[{\"cle\":\"a\",\"action\":\"scenario:absent\"}]}"); Vrai(false, "scenario inconnu refuse"); }
        catch (FormatException e) { Vrai(e.Message.Contains("scenario inconnu"), "scenario inconnu refuse"); }
        Egal("44", (p.Scenarios["consultation_adulte"].Etapes.Count + p.Scenarios["consultation_enfant"].Etapes.Count).ToString(), "nombre d'etapes des scenarios");

        // --- config.ini
        var r = new Reglages();
        r.Lire("[general]\r\ndossier_patient=D:\\Patients\r\netiquette=1\r\n[raccourcis]\r\nadulte=^XButton1\r\n");
        Egal("D:\\Patients", r.DossierPatient, "ini dossier patient");
        Vrai(r.EtiquetteActive && r.JustifierDocs, "ini etiquette / justifier");
        Egal("^XButton1", r.Lire("raccourcis", "adulte", "^MButton"), "ini raccourci");

        Console.WriteLine((total - echecs) + "/" + total + " tests reussis");
        Environment.Exit(echecs == 0 ? 0 : 1);
    }
}
