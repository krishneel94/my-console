# "Update my-console" in Playnite starts this SYSTEM task (users may start it, not change it).
Step 'Updates from GitHub releases' {
    if (-not $Cfg.updates) { Skip 'off'; return }
    Set-SystemTask 'my-console Update' "$Root\tools\update-system.ps1" -Minutes 60
}
