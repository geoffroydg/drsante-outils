# ===========================================================================
# Conversion en PDF des documents du dossier patient - en tache de fond,
# 100 % local (aucun reseau)
#
# Lance par Aplatir_dossier_patient.ps1 apres chaque rangement. Chaque
# document non PDF (image, Word, Excel, texte, HTML...) recoit une copie PDF
# a cote de lui : "nom (ext).pdf". L'ORIGINAL EST TOUJOURS CONSERVE.
#
# Outils utilises (deja presents sur le poste, rien a installer) :
#   - texte (txt, HPRIM...) et images (jpg, png, gif, bmp, tif) : conversion
#     DIRECTE par l'outil (PdfSimple.ps1), sans navigateur, quasi instantanee ;
#   - HTML, webp, svg (et secours si la conversion directe echoue) :
#     Microsoft Edge (ou Chrome) en mode invisible,
#     utilise comme simple moteur d'impression : profil vierge et jetable
#     (aucun compte, aucune synchro), JavaScript, rapports de plantage et
#     SmartScreen desactives, reseau coupe (DNS bloque + proxy inexistant) ;
#   - Word / Excel / PowerPoint : Microsoft Office s'il est installe,
#     sinon LibreOffice s'il est installe ; sinon le fichier reste tel quel.
# La conversion travaille sur une COPIE dans un dossier temporaire, supprime
# a la fin. Rapide : jusqu'a 4 documents en parallele, Office ouvert une seule
# fois. Priorite basse : la consultation n'est pas ralentie. Les PDF d'origine
# sont disponibles tout de suite, sans attendre la conversion.
# Journal : compteurs seulement, jamais de nom de fichier.
# ===========================================================================

$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'Commun.ps1')
# Conversion directe texte / images (sinon : navigateur en secours)
$script:PdfDirect = $true
try { . (Join-Path $PSScriptRoot 'PdfSimple.ps1') } catch { $script:PdfDirect = $false }
$script:ExtImagesDirectes = @('jpg', 'jpeg', 'jfif', 'png', 'gif', 'bmp', 'tif', 'tiff')

$dossier = Get-IniValue 'general' 'dossier_patient' ''
if (-not $dossier -or -not (Test-DossierPatientSur $dossier)) { exit }
$logPath = Join-Path $script:ConfigDir 'journal_aplatissement.txt'

try { (Get-Process -Id $PID).PriorityClass = 'BelowNormal' } catch { }

# File d'attente : une seule conversion a la fois. Un lancement pendant une
# conversion attend son tour, puis rescanne le dossier (aucun fichier oublie).
$mutex = New-Object System.Threading.Mutex($false, 'Local\ConvertirPdfDossierPatient')
$tenu = $false
try { $tenu = $mutex.WaitOne([TimeSpan]::FromMinutes(20)) }
catch [System.Threading.AbandonedMutexException] { $tenu = $true }
if (-not $tenu) { exit }

# Restes d'une conversion interrompue (PC eteint en cours) : supprimes
Get-ChildItem -LiteralPath ([IO.Path]::GetTempPath()) -Directory -Filter 'DrSantePdf_*' -ErrorAction SilentlyContinue |
    ForEach-Object { Remove-Item -LiteralPath $_.FullName -Recurse -Force -ErrorAction SilentlyContinue }

$tmpRoot = Join-Path ([IO.Path]::GetTempPath()) ('DrSantePdf_' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $tmpRoot -Force | Out-Null

function Write-Log([string]$Message) {
    try { "$(Get-Date -Format 'yyyy-MM-dd HH:mm:ss') - $Message" | Out-File -FilePath $logPath -Append -Encoding UTF8 } catch { }
}

function ConvertTo-HtmlTexte([string]$s) {
    return $s.Replace('&', '&amp;').Replace('<', '&lt;').Replace('>', '&gt;')
}

# RAPIDITE :
#  - plusieurs conversions par le navigateur en PARALLELE (jusqu'a 4) ;
#  - Word / Excel / PowerPoint ouverts UNE seule fois pour tous les documents,
#    pendant que le navigateur travaille en meme temps sur les autres.
$maxParalleles = [Math]::Max(2, [Math]::Min(4, [Environment]::ProcessorCount))
$delaiMaxNav   = 120   # secondes par document avant abandon

# --- Navigateur (Edge / Chrome) : images, texte, HTML -> PDF ----------------
function Get-Navigateur {
    $c = @(
        (Join-Path ${env:ProgramFiles(x86)} 'Microsoft\Edge\Application\msedge.exe'),
        (Join-Path $env:ProgramFiles 'Microsoft\Edge\Application\msedge.exe'),
        (Join-Path $env:ProgramFiles 'Google\Chrome\Application\chrome.exe'),
        (Join-Path ${env:ProgramFiles(x86)} 'Google\Chrome\Application\chrome.exe'),
        (Join-Path $env:LOCALAPPDATA 'Google\Chrome\Application\chrome.exe')
    )
    foreach ($p in $c) { if ($p -and (Test-Path -LiteralPath $p)) { return $p } }
    return $null
}
$script:Navigateur = Get-Navigateur

# Lance (sans attendre) l'impression PDF d'une page ; renvoie le processus.
# Chaque conversion a son propre profil jetable (sinon les instances
# paralleles se rejoindraient).
function Start-Navigateur([string]$Page, [string]$Pdf, [string]$Profil) {
    $url = ([Uri]$Page).AbsoluteUri
    $arguments = @(
        '--headless', '--disable-gpu', '--no-first-run', '--no-default-browser-check',
        '--disable-extensions', '--disable-sync', '--disable-background-networking',
        '--disable-component-update', '--disable-default-apps', '--disable-domain-reliability',
        '--disable-breakpad', '--disable-crash-reporter', '--no-pings', '--metrics-recording-only',
        '--disable-features=msSmartScreenProtection,AutofillServerCommunication,OptimizationHints,Translate',
        '--blink-settings=scriptEnabled=false',
        # RESEAU COUPE pour CET Edge invisible seulement (pas pour le poste) :
        # aucun nom d'internet n'est resolu, et toute connexion (meme vers une
        # adresse IP) part vers un proxy inexistant
        '--host-resolver-rules="MAP * ~NOTFOUND"',
        '--proxy-server="127.0.0.1:9"', '--proxy-bypass-list="<-loopback>"',
        ('--user-data-dir="{0}"' -f $Profil),
        '--no-pdf-header-footer', '--print-to-pdf-no-header',
        ('--print-to-pdf="{0}"' -f $Pdf),
        ('"{0}"' -f $url)
    )
    return (Start-Process -FilePath $script:Navigateur -ArgumentList $arguments -WindowStyle Hidden -PassThru)
}

function New-PageHtml([string]$Dossier, [string]$Corps, [string]$Style) {
    $page = Join-Path $Dossier 'page.html'
    $html = "<!DOCTYPE html><html><head><meta charset=`"utf-8`"><style>@page{margin:10mm}body{margin:0}$Style</style></head><body>$Corps</body></html>"
    [IO.File]::WriteAllText($page, $html, (New-Object Text.UTF8Encoding($true)))
    return $page
}

$styleImage = 'img{display:block;margin:0 auto;max-width:100%;max-height:272mm;object-fit:contain;page-break-after:always}img:last-child{page-break-after:auto}'
$styleTexte = 'pre{white-space:pre-wrap;word-wrap:break-word;font:10pt Consolas,monospace}'

# Page a imprimer selon le type (dans le dossier de travail du document)
function Get-PageAImprimer($Job) {
    switch ($Job.Type) {
        'html'  { return $Job.Copie }
        'image' {
            $corps = '<img src="{0}">' -f [Uri]::EscapeDataString([IO.Path]::GetFileName($Job.Copie))
            return (New-PageHtml $Job.Dir $corps $styleImage)
        }
        'tiff'  {
            # Scans de plusieurs pages : chaque page -> PNG
            Add-Type -AssemblyName System.Drawing
            $img = [System.Drawing.Image]::FromFile($Job.Copie)
            $corps = ''
            try {
                $dim = New-Object System.Drawing.Imaging.FrameDimension($img.FrameDimensionsList[0])
                $n = $img.GetFrameCount($dim)
                for ($i = 0; $i -lt $n; $i++) {
                    [void]$img.SelectActiveFrame($dim, $i)
                    $png = "page_$i.png"
                    $img.Save((Join-Path $Job.Dir $png), [System.Drawing.Imaging.ImageFormat]::Png)
                    $corps += '<img src="{0}">' -f $png
                }
            } finally { $img.Dispose() }
            return (New-PageHtml $Job.Dir $corps $styleImage)
        }
        'texte' {
            # UTF-8 si valide, sinon Windows (accents des anciens fichiers HPRIM)
            $octets = [IO.File]::ReadAllBytes($Job.Copie)
            try   { $texte = (New-Object Text.UTF8Encoding($false, $true)).GetString($octets) }
            catch { $texte = [Text.Encoding]::GetEncoding(1252).GetString($octets) }
            $texte = $texte.TrimStart([char]0xFEFF)
            return (New-PageHtml $Job.Dir ('<pre>' + (ConvertTo-HtmlTexte $texte) + '</pre>') $styleTexte)
        }
    }
}

# --- Conversion directe (texte, images) : quasi instantanee ----------------
function Test-Direct([IO.FileInfo]$F, [string]$Type) {
    if (-not $script:PdfDirect) { return $false }
    if ($Type -eq 'texte') { return $true }
    return ((@('image', 'tiff') -contains $Type) -and
        ($script:ExtImagesDirectes -contains $F.Extension.TrimStart('.').ToLowerInvariant()))
}

function Convert-Direct($Job) {
    try {
        if ($Job.Type -eq 'texte') { [void][DrSante.PdfSimple]::TexteVersPdf((Read-TexteFichier $Job.Copie), $Job.Pdf) }
        else { [void][DrSante.PdfSimple]::ImageVersPdf($Job.Copie, $Job.Pdf) }
        return ((Test-Path -LiteralPath $Job.Pdf) -and (Get-Item -LiteralPath $Job.Pdf).Length -gt 0)
    } catch { return $false }
}

# --- Microsoft Office : une instance par logiciel, reutilisee ---------------
$script:Office = @{}
function Close-Com($o) { if ($o) { try { [void][Runtime.InteropServices.Marshal]::ReleaseComObject($o) } catch { } } }

function Get-AppOffice([string]$Nom) {
    if ($script:Office.ContainsKey($Nom)) { return $script:Office[$Nom] }
    $app = $null
    try {
        $app = New-Object -ComObject "$Nom.Application"
        if ($Nom -ne 'PowerPoint') { $app.Visible = $false }
        if ($Nom -eq 'Word') { $app.DisplayAlerts = 0 } elseif ($Nom -eq 'Excel') { $app.DisplayAlerts = $false }
        try { $app.AutomationSecurity = 3 } catch { }   # macros desactivees
    } catch { $app = $null }
    $script:Office[$Nom] = $app   # $null = absent : on ne reessaie pas
    return $app
}

function Close-Office {
    foreach ($nom in @($script:Office.Keys)) {
        $app = $script:Office[$nom]
        if (-not $app) { continue }
        try { if ($nom -eq 'Word') { $app.Quit(0) } else { $app.Quit() } } catch { }
        Close-Com $app
    }
    $script:Office = @{}
}

function Convert-Office($Job) {
    $doc = $null
    switch ($Job.Type) {
        'word' {
            $app = Get-AppOffice 'Word'; if (-not $app) { return $false }
            try {
                # Mot de passe factice : un document protege echoue au lieu de bloquer
                $doc = $app.Documents.Open($Job.Copie, $false, $true, $false, 'x', 'x')
                $doc.ExportAsFixedFormat($Job.Pdf, 17)
                return $true
            } catch { return $false }
            finally { if ($doc) { try { $doc.Close(0) } catch { }; Close-Com $doc } }
        }
        'excel' {
            $app = Get-AppOffice 'Excel'; if (-not $app) { return $false }
            try {
                $doc = $app.Workbooks.Open($Job.Copie, 0, $true, [Type]::Missing, 'x')
                $doc.ExportAsFixedFormat(0, $Job.Pdf)
                return $true
            } catch { return $false }
            finally { if ($doc) { try { $doc.Close($false) } catch { }; Close-Com $doc } }
        }
        'ppt' {
            $app = Get-AppOffice 'PowerPoint'; if (-not $app) { return $false }
            try {
                $doc = $app.Presentations.Open($Job.Copie, -1, 0, 0)   # lecture seule, sans fenetre
                $doc.SaveAs($Job.Pdf, 32)
                return $true
            } catch { return $false }
            finally { if ($doc) { try { $doc.Close() } catch { }; Close-Com $doc } }
        }
    }
    return $false
}

# --- LibreOffice (si installe, a defaut d'Office) ---------------------------
function Convert-LibreOffice($Job) {
    $so = @(
        (Join-Path $env:ProgramFiles 'LibreOffice\program\soffice.exe'),
        (Join-Path ${env:ProgramFiles(x86)} 'LibreOffice\program\soffice.exe')
    ) | Where-Object { $_ -and (Test-Path -LiteralPath $_) } | Select-Object -First 1
    if (-not $so) { return $false }
    $sortie = Join-Path $Job.Dir 'lo'
    New-Item -ItemType Directory -Path $sortie -Force | Out-Null
    $profil = ([Uri](Join-Path $tmpRoot 'lo_profil')).AbsoluteUri
    $arguments = @(('"-env:UserInstallation={0}"' -f $profil), '--headless', '--norestore',
        '--convert-to', 'pdf', '--outdir', ('"{0}"' -f $sortie), ('"{0}"' -f $Job.Copie))
    $p = Start-Process -FilePath $so -ArgumentList $arguments -WindowStyle Hidden -PassThru
    if (-not $p.WaitForExit(180000)) { try { $p.Kill() } catch { }; return $false }
    $res = Join-Path $sortie ([IO.Path]::GetFileNameWithoutExtension($Job.Copie) + '.pdf')
    if (-not (Test-Path -LiteralPath $res)) { return $false }
    Move-Item -LiteralPath $res -Destination $Job.Pdf -Force
    return $true
}

# --- Preparation et fin d'un document ---------------------------------------
$script:numJob = 0
function New-Job([IO.FileInfo]$F) {
    $script:numJob++
    $dir = Join-Path $tmpRoot ("d{0}" -f $script:numJob)
    New-Item -ItemType Directory -Path $dir -Force | Out-Null
    # Copie de travail (nom neutre) : l'original n'est jamais ouvert ni verrouille
    $copie = Join-Path $dir ('source' + $F.Extension.ToLowerInvariant())
    Copy-Item -LiteralPath $F.FullName -Destination $copie -Force
    return [pscustomobject]@{
        F = $F; Type = (Get-TypeConversion $F); Dir = $dir; Copie = $copie
        Pdf = (Join-Path $dir 'resultat.pdf'); Proc = $null; Debut = $null
    }
}

$script:convertis = 0; $script:echecs = 0
function Complete-Job($Job) {
    $ok = (Test-Path -LiteralPath $Job.Pdf) -and (Get-Item -LiteralPath $Job.Pdf).Length -gt 0
    # SECURITE : si le dossier a ete vide entre-temps (patient suivant), le PDF
    # n'y est PAS depose.
    if ($ok -and (Test-Path -LiteralPath $Job.F.FullName)) {
        $dest = Join-Path $dossier (Get-NomPdfConverti $Job.F)
        try {
            if (-not (Test-Path -LiteralPath $dest)) { Move-Item -LiteralPath $Job.Pdf -Destination $dest }
        } catch { $ok = $false }
    } else { $ok = $false }
    if ($ok) { $script:convertis++ } else { $script:echecs++ }
    Remove-Item -LiteralPath $Job.Dir -Recurse -Force -ErrorAction SilentlyContinue
    Update-Progression
}

# --- Icone de progression (pres de l'horloge) -------------------------------
Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.Drawing
$script:tray = $null; $script:total = 0
function Update-Progression {
    if (-not $script:tray) { return }
    $fait = $script:convertis + $script:echecs
    try { $script:tray.Text = "Conversion PDF : $fait / $($script:total)" } catch { }
}

# --- Boucle principale ------------------------------------------------------
$tentes = @{}
try {
    do {
        $nouveaux = @(Get-FichiersAConvertir $dossier | Where-Object { -not $tentes.ContainsKey($_.FullName) })
        if ($nouveaux.Count -eq 0) { break }
        foreach ($f in $nouveaux) { $tentes[$f.FullName] = $true }
        $script:total += $nouveaux.Count

        if (-not $script:tray) {
            $script:tray = New-Object System.Windows.Forms.NotifyIcon
            $script:tray.Icon = [System.Drawing.SystemIcons]::Information
            $script:tray.Visible = $true
            if ($nouveaux.Count -ge 5) {
                $script:tray.ShowBalloonTip(3000, 'Dossier patient', "Conversion en PDF de $($nouveaux.Count) document(s)... Les PDF d'origine sont déjà prêts.", 'Info')
            }
        }
        Update-Progression

        $fileNav = New-Object System.Collections.Generic.Queue[object]
        $fileOffice = New-Object System.Collections.Generic.Queue[object]
        $fileDirect = New-Object System.Collections.Generic.Queue[object]
        foreach ($f in $nouveaux) {
            $t = Get-TypeConversion $f
            if (@('word', 'excel', 'ppt') -contains $t) { $fileOffice.Enqueue($f) }
            elseif (Test-Direct $f $t) { $fileDirect.Enqueue($f) }
            else { $fileNav.Enqueue($f) }
        }
        $enCours = New-Object System.Collections.Generic.List[object]

        # 0) Texte et images : conversion directe, d'abord (la plus rapide) ;
        #    en cas d'echec, le document passe par le navigateur.
        while ($fileDirect.Count -gt 0) {
            $f = $fileDirect.Dequeue()
            try {
                $j = New-Job $f
                if (Convert-Direct $j) { Complete-Job $j }
                else { Remove-Item -LiteralPath $j.Dir -Recurse -Force -ErrorAction SilentlyContinue; $fileNav.Enqueue($f) }
            } catch { $fileNav.Enqueue($f) }
        }

        while ($fileNav.Count -gt 0 -or $enCours.Count -gt 0 -or $fileOffice.Count -gt 0) {
            # 1) Navigateur : recupere les conversions finies (ou trop longues)
            foreach ($j in @($enCours)) {
                $fini = $j.Proc.HasExited
                if (-not $fini -and ((Get-Date) - $j.Debut).TotalSeconds -gt $delaiMaxNav) {
                    try { $j.Proc.Kill() } catch { }
                    $fini = $true
                }
                if ($fini) { [void]$enCours.Remove($j); Start-Sleep -Milliseconds 100; Complete-Job $j }
            }
            # 2) Navigateur : remplit les places libres
            while ($fileNav.Count -gt 0 -and $enCours.Count -lt $maxParalleles) {
                $f = $fileNav.Dequeue()
                try {
                    $j = New-Job $f
                    if (-not $script:Navigateur) { Complete-Job $j; continue }
                    $page = Get-PageAImprimer $j
                    $j.Proc = Start-Navigateur $page $j.Pdf (Join-Path $j.Dir 'profil')
                    $j.Debut = Get-Date
                    $enCours.Add($j)
                } catch { $script:echecs++; Update-Progression }
            }
            # 3) Office : un document pendant que le navigateur travaille
            if ($fileOffice.Count -gt 0) {
                $f = $fileOffice.Dequeue()
                try {
                    $j = New-Job $f
                    if (-not (Convert-Office $j)) { [void](Convert-LibreOffice $j) }
                    Complete-Job $j
                } catch { $script:echecs++; Update-Progression }
            } elseif ($enCours.Count -gt 0) {
                Start-Sleep -Milliseconds 150
            }
        }
    } while ($true)
}
finally {
    Close-Office
    try { Remove-Item -LiteralPath $tmpRoot -Recurse -Force -ErrorAction SilentlyContinue } catch { }
    try { $mutex.ReleaseMutex() } catch { }
}

if ($script:total -gt 0) {
    Write-Log "Conversion PDF : $($script:convertis) document(s) convertis, $($script:echecs) non convertis (original conserve)"
    try {
        $msg = "Conversion terminée : $($script:convertis) document(s) en PDF. Prêt pour Heidi."
        if ($script:echecs -gt 0) { $msg += " $($script:echecs) non convertible(s) : gardé(s) tel(s) quel(s)." }
        $script:tray.ShowBalloonTip(4000, 'Dossier patient', $msg, 'Info')
        Start-Sleep -Seconds 5
    } catch { }
}
if ($script:tray) { try { $script:tray.Visible = $false; $script:tray.Dispose() } catch { } }
