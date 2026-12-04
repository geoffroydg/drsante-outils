#Requires AutoHotkey v2.0
#NoTrayIcon
; ===========================================================================
; Lanceur de la VERSION PORTABLE (cle USB) de Dr Sante outils.
; DrSante.exe (AutoHotkey v2 officiel, renomme) execute automatiquement ce
; fichier car il porte le meme nom. Rien n'est installe sur l'ordinateur.
; ===========================================================================
Run('"' A_AhkPath '" "' A_ScriptDir '\scripts\DrSante.ahk"', A_ScriptDir)
