// Extraction des blocs de la synthese Heidi (portage fidele de scripts/DrSante.ahk).
// Code PUR : aucune dependance a Windows, teste par application/tests/Tests.cs.
// C# 5 (compilateur csc.exe fourni avec Windows / .NET Framework 4.x).
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace DrSanteAssistant
{
    public class Document
    {
        public string Balise;
        public string Libelle;
        public string Texte;
        public string Titre;          // ordonnances / imagerie : champ "Titre" de Dr Sante
        public string SousCategorie;  // ordonnances / imagerie : champ "Sous-categorie"
        public bool Justifier;
        public List<Etape> Etapes;    // sequence de collage propre a ce document
    }

    public static class Extraction
    {
        const RegexOptions IS = RegexOptions.IgnoreCase | RegexOptions.Singleline;

        static string Tr(string s) { return (s ?? "").Trim(' ', '\t', '\r', '\n'); }

        // Contenu d'un champ de consultation [TAG] : jusqu'a la prochaine balise
        // connue (ligne seule, gras toleré), ---DOC--- ou la fin du texte.
        public static string Section(string texte, string balise, IEnumerable<string> balisesConnues)
        {
            if (string.IsNullOrEmpty(texte)) return "";
            string connues = string.Join("|", balisesConnues.Select(Regex.Escape));
            string motif = @"\[" + Regex.Escape(balise) + @"\][ \t]*\*{0,2}[ \t]*\r?\n(.*?)(?=^[ \t]*\*{0,2}[ \t]*\[(?:" + connues + @")\]|^[ \t]*---DOC---|\z)";
            Match m = Regex.Match(texte, motif, IS | RegexOptions.Multiline);
            return m.Success ? Tr(m.Groups[1].Value) : "";
        }

        public static bool Contient(string texte, string balise)
        {
            return texte != null && texte.IndexOf("[" + balise + "]", StringComparison.Ordinal) >= 0;
        }

        // Tous les blocs [TAG]...[FIN_TAG]. Fin du bloc : [FIN_TAG], ou (si Heidi
        // l'oublie) ---DOC---, la balise d'un autre document, ou la fin du texte.
        public static List<string> Blocs(string texte, string balise, IEnumerable<string> autres)
        {
            var blocs = new List<string>();
            if (string.IsNullOrEmpty(texte)) return blocs;
            string a = string.Join("|", autres.Select(Regex.Escape));
            string motif = @"\[" + Regex.Escape(balise) + @"\][ \t]*\r?\n(.*?)(?=^[ \t]*(?:\[FIN_" + Regex.Escape(balise) + @"\]|---DOC---|\[(?:" + a + @")\])|\z)";
            foreach (Match m in Regex.Matches(texte, motif, IS | RegexOptions.Multiline))
            {
                string c = Tr(m.Groups[1].Value);
                if (c != "") blocs.Add(c);
            }
            return blocs;
        }

        static string[] Lignes(string t) { return Regex.Split(t ?? "", "\r?\n"); }

        // ---------------------------------------------------------------
        // COURRIER : 1re ligne = specialite (repere du menu). Macro d'identite
        // inseree juste apres "Chere Consoeur, Cher Confrere," ; tout ce que
        // Heidi aurait ecrit avant "qui presente" est ignore.
        // ---------------------------------------------------------------
        public static void Courrier(string brut, Macros macros, out string specialite, out string corps)
        {
            string[] l = Lignes(brut);
            specialite = l.Length >= 1 ? l[0].Trim() : "";
            string reste = Tr(string.Join("\r\n", l.Skip(1)));

            int pos = 0;
            Match g = Regex.Match(reste, @"Chère Consœur,\s*Cher Confrère,\s*\r?\n\s*\r?\n", RegexOptions.IgnoreCase);
            if (g.Success) pos = g.Index + g.Length;
            string avant = reste.Substring(0, pos);
            string apresSalut = reste.Substring(pos);
            int q = apresSalut.IndexOf("qui présente", StringComparison.OrdinalIgnoreCase);
            string apres = q >= 0 ? apresSalut.Substring(q) : apresSalut; // filet : on garde tout

            corps = InsererAntecedentsTraitements(avant + macros.CourrierPrefixe + apres, macros);
        }

        // "Ses antecedents sont marques par:" laisse vide => macro Dr Sante.
        public static string InsererAntecedentsTraitements(string corps, Macros macros)
        {
            corps = RemplacerVide(corps, @"(Ses antécédents sont marqués par:[ \t]*)\r?\n[ \t]*\r?\n", macros.Antecedents);
            corps = RemplacerVide(corps, @"(Ses traitements habituels sont:[ \t]*)\r?\n[ \t]*\r?\n", macros.Traitements);
            return corps;
        }

        static string RemplacerVide(string corps, string motif, string macro)
        {
            Match m = Regex.Match(corps, motif, RegexOptions.IgnoreCase);
            if (!m.Success) return corps;
            return corps.Replace(m.Value, m.Groups[1].Value + "\r\n" + macro + "\r\n\r\n");
        }

        // ---------------------------------------------------------------
        // CERTIFICAT : ligne repere retiree (type), gras retire, @IDENTITE@
        // (ancien prompt) fondu dans la phrase.
        // ---------------------------------------------------------------
        public static void Certificat(string brut, Macros macros, out string type, out string corps)
        {
            string[] l = Lignes(brut.Replace("**", ""));
            type = "";
            var sb = new StringBuilder();
            bool joindre = false;
            for (int i = 0; i < l.Length; i++)
            {
                string t = l[i].Trim();
                if (i == 0 && Regex.IsMatch(t, @"^(SPORT|EPS|ENFANT MALADE|VIOLENCES|CRÈCHE|CRECHE|CANTINE|AUTRE)\s*[—–-]", RegexOptions.IgnoreCase))
                {
                    type = t;
                    continue;
                }
                if (t == "@IDENTITE@")
                {
                    string c = sb.ToString().TrimEnd(' ', '\t');
                    sb.Clear().Append(c).Append(' ').Append(macros.CertificatIdentite);
                    joindre = true;
                    continue;
                }
                string ligne = l[i].Replace("@IDENTITE@", macros.CertificatIdentite);
                if (joindre) sb.Append(' ').Append(ligne.TrimStart(' ', '\t'));
                else
                {
                    if (sb.Length > 0) sb.Append("\r\n");
                    sb.Append(ligne);
                }
                joindre = false;
            }
            corps = Tr(sb.ToString());
        }

        // IMAGERIE : retire la ligne repere du type (IRM, SCANNER...).
        public static void Imagerie(string brut, out string type, out string corps)
        {
            string[] l = Lignes(brut.Replace("**", ""));
            type = "";
            int debut = 0;
            if (l.Length >= 1)
            {
                Match m = Regex.Match(l[0].Trim(), @"^(ORDONNANCE D'IMAGERIE\s*[—–-]\s*)?(IRM|SCANNER|DOPPLER|ECHOGRAPHIE|ÉCHOGRAPHIE|MAMMOGRAPHIE|RADIOGRAPHIE)\s*$", RegexOptions.IgnoreCase);
                if (m.Success) { type = m.Groups[2].Value; debut = 1; }
            }
            corps = Tr(string.Join("\r\n", l.Skip(debut)));
        }

        // Retire "TITRE : ..." et "SOUS-CATEGORIE : ..." (valeur par defaut si absentes)
        public static void Titre(string texte, string defaut, out string titre, out string sousCat, out string corps)
        {
            titre = ""; sousCat = "";
            var reste = new List<string>();
            foreach (string l in Lignes(texte))
            {
                Match m;
                if (titre == "" && (m = Regex.Match(l, @"^\s*TITRE\s*:\s*(.+?)\s*$", RegexOptions.IgnoreCase)).Success)
                { titre = m.Groups[1].Value; continue; }
                if (sousCat == "" && (m = Regex.Match(l, @"^\s*SOUS[- ]CAT[ÉE]GORIE\s*:\s*(.+?)\s*$", RegexOptions.IgnoreCase)).Success)
                { sousCat = m.Groups[1].Value; continue; }
                reste.Add(l);
            }
            if (titre == "") titre = defaut;
            if (sousCat == "") sousCat = defaut;
            corps = Tr(string.Join("\r\n", reste));
        }

        public static string TitreCasse(string s)
        {
            if (string.IsNullOrEmpty(s)) return s;
            s = s.ToLowerInvariant();
            return char.ToUpperInvariant(s[0]) + s.Substring(1);
        }

        // ---------------------------------------------------------------
        // Liste de tous les documents du presse-papiers, dans l'ordre du
        // parametrage (courriers, ordonnances, psy, certificats, imagerie).
        // ---------------------------------------------------------------
        public static List<Document> ListerDocuments(string texte, Parametres p)
        {
            var docs = new List<Document>();
            var autres = p.Documents.Select(d => d.Balise).Concat(new[] { "DRSANTE" }).Distinct().ToList();
            foreach (DefDocument d in p.Documents)
            {
                List<string> blocs = Blocs(texte, d.Balise, autres);
                for (int i = 0; i < blocs.Count; i++)
                {
                    string num = blocs.Count > 1 ? " " + (i + 1) + "/" + blocs.Count : "";
                    var doc = new Document { Balise = d.Balise, Justifier = d.Justifier };
                    string b = blocs[i];
                    switch (d.Type)
                    {
                        case "courrier":
                        {
                            string spe, corps;
                            Courrier(b, p.Macros, out spe, out corps);
                            doc.Libelle = d.Libelle + num + (spe != "" ? " — " + spe : "");
                            doc.Texte = corps;
                            break;
                        }
                        case "certificat":
                        {
                            string type, corps;
                            Certificat(b, p.Macros, out type, out corps);
                            doc.Libelle = d.Libelle + num + " — " + (type != "" ? type : "certificat");
                            doc.Texte = corps;
                            break;
                        }
                        case "imagerie":
                        {
                            string type, corps, titre, sc, c2;
                            Imagerie(b, out type, out corps);
                            Titre(corps, type != "" ? TitreCasse(type) : d.Defaut, out titre, out sc, out c2);
                            doc.Libelle = d.Libelle + num + " — " + titre;
                            doc.Texte = c2; doc.Titre = titre; doc.SousCategorie = sc;
                            break;
                        }
                        case "ordonnance":
                        {
                            string titre, sc, corps;
                            Titre(b.Replace("**", ""), d.Defaut, out titre, out sc, out corps);
                            doc.Libelle = d.Libelle + num + " — " + titre;
                            doc.Texte = corps; doc.Titre = titre; doc.SousCategorie = sc;
                            break;
                        }
                        default: // texte brut (ex : psychologue)
                            doc.Libelle = d.Libelle + num;
                            doc.Texte = b.Replace("**", "");
                            break;
                    }
                    doc.Etapes = d.Etapes ?? (doc.Titre != null ? p.EtapesOrdonnance : p.EtapesTexte);
                    docs.Add(doc);
                }
            }
            return docs;
        }

        // ---------------------------------------------------------------
        // Preparation au collage : macros {{X}} -> {X}, mise en forme retiree
        // ---------------------------------------------------------------
        public static string PreparerCollage(string t)
        {
            t = Regex.Replace(t ?? "", @"\{\{(\w+)\}\}", "{$1}");
            return NettoyerMiseEnForme(t);
        }

        public static string NettoyerMiseEnForme(string t)
        {
            t = Regex.Replace(t, @"</?(u|b|i|em|strong|span|mark)\b[^>]*>", "", RegexOptions.IgnoreCase);
            t = t.Replace("**", "").Replace("__", "");
            t = Regex.Replace(t, @"(?<![\w*])\*(?=\S)([^*\r\n]+?)(?<=\S)\*(?![\w*])", "$1");
            t = Regex.Replace(t, @"(?<![\w_])_(?=\S)([^_\r\n]+?)(?<=\S)_(?![\w_])", "$1");
            t = Regex.Replace(t, @"^[ \t]*#{1,6}[ \t]+", "", RegexOptions.Multiline);
            return t;
        }

        // ---------------------------------------------------------------
        // Elements OBLIGATOIRES manquants (alerte apres collage)
        // ---------------------------------------------------------------
        public static List<string> ElementsManquants(string texte)
        {
            var manques = new List<string>();
            string section = "";
            bool vuConstat = false, constatRemplies = false;
            foreach (string ligne in Lignes(texte))
            {
                string t = ligne.Trim();
                if (t == "") continue;
                if (Regex.IsMatch(t, @"^(Déclarations de la personne examinée|Doléances|Constatations médicales|Examens complémentaires et avis|Conclusion)$"))
                {
                    section = t;
                    continue;
                }
                foreach (Match m in Regex.Matches(t, @"\[\s*[ÀàAa] COMPL[ÉEée]TER\s*:\s*([^\]]+)\]"))
                {
                    string extrait = t.Length > 60 ? t.Substring(0, 57) + "..." : t;
                    manques.Add(m.Groups[1].Value.Trim() + " manquant(e) : " + extrait);
                }
                if (t.Contains("DÉTERMINER PAR LE MÉDECIN]") || t.Contains("déterminer par le médecin]"))
                    manques.Add("ITT manquante : sa durée est indispensable au certificat initial");
                else if (t.StartsWith("Je soussigné", StringComparison.Ordinal) && Regex.IsMatch(t, @"examiné le [^\s,]+ à \[[^\]]*compl", RegexOptions.IgnoreCase))
                    manques.Add("Heure de l'examen : mention obligatoire du certificat initial");
                if (section == "Constatations médicales")
                {
                    vuConstat = true;
                    if (!Regex.IsMatch(t, @"^-?\s*\[[^\]]*\]\.?$")) constatRemplies = true;
                }
            }
            if (vuConstat && !constatRemplies)
                manques.Add("Aucune constatation médicale : le certificat ne décrit aucun examen ni lésion");
            return manques;
        }

        // Etiquette carnet de sante (bloc juste avant [DRSANTE])
        public static string Etiquette(string texte)
        {
            Match m = Regex.Match(texte ?? "", @"\[ETIQUETTE CARNET DE SANT.\]\s*\r?\n(.*?)(?=\r?\n\s*\*{0,2}\s*\[DRSANTE\])", IS);
            return m.Success ? Tr(Tr(m.Groups[1].Value).Replace("**", "")) : "";
        }

        // Prompt Heidi : bloc #@ETIQUETTE_DEBUT/FIN garde ou retire selon le poste
        public static string FiltrerPrompt(string prompt, bool avecEtiquette)
        {
            var sb = new StringBuilder();
            bool saute = false;
            foreach (string l in Lignes(prompt))
            {
                if (l.StartsWith("#@ETIQUETTE_DEBUT", StringComparison.Ordinal)) { saute = !avecEtiquette; continue; }
                if (l.StartsWith("#@ETIQUETTE_FIN", StringComparison.Ordinal)) { saute = false; continue; }
                if (!saute) sb.Append(l).Append("\r\n");
            }
            return sb.ToString().TrimEnd('\r', '\n');
        }
    }
}
