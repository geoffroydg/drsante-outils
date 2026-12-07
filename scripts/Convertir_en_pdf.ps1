# ===========================================================================
# Conversion en PDF des documents du dossier patient - en tache de fond,
# 100 % local (aucun reseau)
#
# Lance par Aplatir_dossier_patient.ps1 apres chaque rangement. Chaque
# document non PDF (image, Word, Excel, texte, HTML...) recoit une copie PDF
# a cote de lui : "nom (ext).pdf". L'ORIGINAL EST TOUJOURS CONSERVE.
#
# Outils utilises (deja presents sur le poste, rien a installer) :
#   - images, texte, HTML : Microsoft Edge (ou Chrome) en mode invisible,
#     utilise comme simple moteur d'impression : profil vierge et jetable
#     (aucun compte, aucune synchro), JavaScript, rapports de plantage et
#     SmartScreen desactives, reseau coupe (DNS bloque + proxy inexistant) ;
#   - Word / Excel / PowerPoint : Microsoft Office s'il est installe,
#     sinon LibreOffice s'il est installe ; sinon le fichier reste tel quel.
# La conversion travaille sur une COPIE dans un dossier temporaire, supprime
# a la fin. Priorite basse : le poste n'est pas ralenti.
# Journal : compteurs seulement, jamais de nom de fichier.
# ===========================================================================

$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'Commun.ps1')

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

function Convert-ParNavigateur([string]$Page, [string]$Pdf) {
    if (-not $script:Navigateur) { return $false }
    $profil = Join-Path $tmpRoot 'profil'
    $url = ([Uri]$Page).AbsoluteUri
    $arguments = @(
        '--headless', '--disable-gpu', '--no-first-run', '--no-default-browser-check',
        '--disable-extensions', '--disable-sync', '--disable-background-networking',
        '--disable-component-update', '--disable-default-apps', '--disable-domain-reliability',
        '--disable-breakpad', '--disable-crash-reporter', '--no-pings', '--metrics-recording-only',
        '--disable-features=msSmartScreenProtection,AutofillServerCommunication,OptimizationHints,Translate',
        '--blink-settings=scriptEnabled=false',
        # RESEAU COUPE, double verrou : aucun nom d'internet n'est resolu, et
        # toute connexion (meme vers une adresse IP) part vers un proxy inexistant
        '--host-resolver-rules="MAP * ~NOTFOUND"',
        '--proxy-server="127.0.0.1:9"', '--proxy-bypass-list="<-loopback>"',
        ('--user-data-dir="{0}"' -f $profil),
        '--no-pdf-header-footer', '--print-to-pdf-no-header',
        ('--print-to-pdf="{0}"' -f $Pdf),
        ('"{0}"' -f $url)
    )
    $p = Start-Process -FilePath $script:Navigateur -ArgumentList $arguments -WindowStyle Hidden -PassThru
    if (-not $p.WaitForExit(120000)) { try { $p.Kill() } catch { }; return $false }
    Start-Sleep -Milliseconds 300
    return ((Test-Path -LiteralPath $Pdf) -and (Get-Item -LiteralPath $Pdf).Length -gt 0)
}

function New-PageHtml([string]$Corps, [string]$Style) {
    $page = Join-Path $tmpRoot ('page_' + [guid]::NewGuid().ToString('N') + '.html')
    $html = "<!DOCTYPE html><html><head><meta charset=`"utf-8`"><style>@page{margin:10mm}body{margin:0}$Style</style></head><body>$Corps</body></html>"
    [IO.File]::WriteAllText($page, $html, (New-Object Text.UTF8Encoding($true)))
    return $page
}

$styleImage = 'img{display:block;margin:0 auto;max-width:100%;max-height:272mm;object-fit:contain;page-break-after:always}img:last-child{page-break-after:auto}'

function Convert-Image([string]$Copie, [string]$Pdf) {
    $nom = [IO.Path]::GetFileName($Copie)
    $corps = '<img src="{0}">' -f [Uri]::EscapeDataString($nom)
    return (Convert-ParNavigateur (New-PageHtml $corps $styleImage) $Pdf)
}

# TIFF (souvent des scans de plusieurs pages) : chaque page -> PNG
function Convert-Tiff([string]$Copie, [string]$Pdf) {
    Add-Type -AssemblyName System.Drawing
    $img = [System.Drawing.Image]::FromFile($Copie)
    $corps = ''
    try {
        $dim = New-Object System.Drawing.Imaging.FrameDimension($img.FrameDimensionsList[0])
        $n = $img.GetFrameCount($dim)
        for ($i = 0; $i -lt $n; $i++) {
            [void]$img.SelectActiveFrame($dim, $i)
            $png = "tiff_page_$i.png"
            $img.Save((Join-Path $tmpRoot $png), [System.Drawing.Imaging.ImageFormat]::Png)
            $corps += '<img src="{0}">' -f $png
        }
    } finally { $img.Dispose() }
    return (Convert-ParNavigateur (New-PageHtml $corps $styleImage) $Pdf)
}

function Convert-Texte([string]$Copie, [string]$Pdf) {
    $octets = [IO.File]::ReadAllBytes($Copie)
    try   { $texte = (New-Object Text.UTF8Encoding($false, $true)).GetString($octets) }
    catch { $texte = [Text.Encoding]::GetEncoding(1252).GetString($octets) }
    $texte = $texte.TrimStart([char]0xFEFF)
    $corps = '<pre>' + (ConvertTo-HtmlTexte $texte) + '</pre>'
    return (Convert-ParNavigateur (New-PageHtml $corps 'pre{white-space:pre-wrap;word-wrap:break-word;font:10pt Consolas,monospace}') $Pdf)
}

function Convert-Html([string]$Copie, [string]$Pdf) { return (Convert-ParNavigateur $Copie $Pdf) }

# --- Microsoft Office (si installe) ----------------------------------------
function Close-Com($o) { if ($o) { try { [void][Runtime.InteropServices.Marshal]::ReleaseComObject($o) } catch { } } }

function Convert-Word([string]$Copie, [string]$Pdf) {
    try { $app = New-Object -ComObject Word.Application } catch { return $false }
    $doc = $null
    try {
        $app.Visible = $false; $app.DisplayAlerts = 0
        try { $app.AutomationSecurity = 3 } catch { }   # macros desactivees
        # Mot de passe factice : un document protege echoue au lieu de bloquer
        $doc = $app.Documents.Open($Copie, $false, $true, $false, 'x', 'x')
        $doc.ExportAsFixedFormat($Pdf, 17)
        return $true
    } catch { return $false }
    finally {
        if ($doc) { try { $doc.Close(0) } catch { } }
        try { $app.Quit(0) } catch { }
        Close-Com $doc; Close-Com $app
    }
}

function Convert-Excel([string]$Copie, [string]$Pdf) {
    try { $app = New-Object -ComObject Excel.Application } catch { return $false }
    $wb = $null
    try {
        $app.Visible = $false; $app.DisplayAlerts = $false
        try { $app.AutomationSecurity = 3 } catch { }
        $wb = $app.Workbooks.Open($Copie, 0, $true, [Type]::Missing, 'x')
        $wb.ExportAsFixedFormat(0, $Pdf)
        return $true
    } catch { return $false }
    finally {
        if ($wb) { try { $wb.Close($false) } catch { } }
        try { $app.Quit() } catch { }
        Close-Com $wb; Close-Com $app
    }
}

function Convert-PowerPoint([string]$Copie, [string]$Pdf) {
    try { $app = New-Object -ComObject PowerPoint.Application } catch { return $false }
    $pr = $null
    try {
        try { $app.AutomationSecurity = 3 } catch { }
        $pr = $app.Presentations.Open($Copie, -1, 0, 0)   # lecture seule, sans fenetre
        $pr.SaveAs($Pdf, 32)
        return $true
    } catch { return $false }
    finally {
        if ($pr) { try { $pr.Close() } catch { } }
        try { $app.Quit() } catch { }
        Close-Com $pr; Close-Com $app
    }
}

# --- LibreOffice (si installe, a defaut d'Office) ---------------------------
function Convert-LibreOffice([string]$Copie, [string]$Pdf) {
    $so = @(
        (Join-Path $env:ProgramFiles 'LibreOffice\program\soffice.exe'),
        (Join-Path ${env:ProgramFiles(x86)} 'LibreOffice\program\soffice.exe')
    ) | Where-Object { $_ -and (Test-Path -LiteralPath $_) } | Select-Object -First 1
    if (-not $so) { return $false }
    $sortie = Join-Path $tmpRoot 'lo'
    New-Item -ItemType Directory -Path $sortie -Force | Out-Null
    $profil = ([Uri](Join-Path $tmpRoot 'lo_profil')).AbsoluteUri
    $arguments = @(('"-env:UserInstallation={0}"' -f $profil), '--headless', '--norestore',
        '--convert-to', 'pdf', '--outdir', ('"{0}"' -f $sortie), ('"{0}"' -f $Copie))
    $p = Start-Process -FilePath $so -ArgumentList $arguments -WindowStyle Hidden -PassThru
    if (-not $p.WaitForExit(180000)) { try { $p.Kill() } catch { }; return $false }
    $res = Join-Path $sortie ([IO.Path]::GetFileNameWithoutExtension($Copie) + '.pdf')
    if (-not (Test-Path -LiteralPath $res)) { return $false }
    Move-Item -LiteralPath $res -Destination $Pdf -Force
    return $true
}

# --- Un fichier -------------------------------------------------------------
function Convert-Fichier([IO.FileInfo]$F) {
    $type = Get-TypeConversion $F
    # Copie de travail (nom neutre : l'original n'est jamais ouvert ni verrouille)
    $copie = Join-Path $tmpRoot ('source' + $F.Extension.ToLowerInvariant())
    $pdf   = Join-Path $tmpRoot 'resultat.pdf'
    foreach ($x in @($copie, $pdf)) { if (Test-Path -LiteralPath $x) { Remove-Item -LiteralPath $x -Force } }
    Copy-Item -LiteralPath $F.FullName -Destination $copie -Force

    $ok = switch ($type) {
        'image' { Convert-Image $copie $pdf }
        'tiff'  { Convert-Tiff  $copie $pdf }
        'texte' { Convert-Texte $copie $pdf }
        'html'  { Convert-Html  $copie $pdf }
        'word'  { (Convert-Word $copie $pdf) -or (Convert-LibreOffice $copie $pdf) }
        'excel' { (Convert-Excel $copie $pdf) -or (Convert-LibreOffice $copie $pdf) }
        'ppt'   { (Convert-PowerPoint $copie $pdf) -or (Convert-LibreOffice $copie $pdf) }
        default { $false }
    }
    $ok = [bool]($ok | Select-Object -Last 1)
    if (-not $ok -or -not (Test-Path -LiteralPath $pdf)) { return $false }

    # SECURITE : si le dossier a ete vide entre-temps (patient suivant), le PDF
    # n'y est PAS depose.
    if (-not (Test-Path -LiteralPath $F.FullName)) { return $false }
    $dest = Join-Path $dossier (Get-NomPdfConverti $F)
    if (Test-Path -LiteralPath $dest) { return $true }
    Move-Item -LiteralPath $pdf -Destination $dest
    return $true
}

# --- Boucle : jusqu'a ce qu'il n'y ait plus rien de nouveau a convertir ----
$convertis = 0; $echecs = 0
$tentes = @{}
try {
    do {
        $nouveaux = @(Get-FichiersAConvertir $dossier | Where-Object { -not $tentes.ContainsKey($_.FullName) })
        foreach ($f in $nouveaux) {
            $tentes[$f.FullName] = $true
            try { if (Convert-Fichier $f) { $convertis++ } else { $echecs++ } }
            catch { $echecs++ }
        }
    } while ($nouveaux.Count -gt 0)
}
finally {
    try { Remove-Item -LiteralPath $tmpRoot -Recurse -Force -ErrorAction SilentlyContinue } catch { }
    try { $mutex.ReleaseMutex() } catch { }
}

if ($convertis -gt 0 -or $echecs -gt 0) {
    Write-Log "Conversion PDF : $convertis document(s) convertis, $echecs non convertis (original conserve)"
    try {
        Add-Type -AssemblyName System.Windows.Forms
        Add-Type -AssemblyName System.Drawing
        $t = New-Object System.Windows.Forms.NotifyIcon
        $t.Icon = [System.Drawing.SystemIcons]::Information; $t.Visible = $true
        $msg = "$convertis document(s) convertis en PDF (originaux conservés)."
        if ($echecs -gt 0) { $msg += " $echecs non convertible(s) : gardés tels quels." }
        $t.ShowBalloonTip(4000, 'Dossier patient', $msg, 'Info')
        Start-Sleep -Seconds 5
        $t.Dispose()
    } catch { }
}
