# A local, private AI chat (llama.cpp on the graphics card, Vulkan) behind llama-swap on port 8080. llama-swap starts
# the model on the first request and stops it after 10 idle minutes. LocalAI.exe runs it hidden in the user's session
# (Vulkan needs the desktop session) and stops it while a video or game runs, so those always get the graphics card.
# Reachable from this network and the tailnet only.
$llmDir = 'C:\ProgramData\LocalLLM'

Step 'Local AI chat' {
    if (-not $Cfg.local_llm) { Skip 'off'; return }
    $server = "$llmDir\llama\llama-server.exe"; $swap = "$llmDir\swap\llama-swap.exe"
    $model = "$llmDir\models\$(Split-Path $Cfg.local_llm_model_url -Leaf)"
    $fresh = $false
    New-Item -ItemType Directory "$llmDir\models" -Force | Out-Null
    foreach ($p in @(@($server, $Cfg.llamacpp_url, $Cfg.llamacpp_sha256, 'llama'), @($swap, $Cfg.llama_swap_url, $Cfg.llama_swap_sha256, 'swap'))) {
        if (Test-Installed $p[0] $p[2]) { continue }
        $zip = Get-Download $p[1] (Split-Path $p[1] -Leaf) $p[2]
        Stop-App LocalAI, llama-swap, llama-server; Remove-Item "$llmDir\$($p[3])" -Recurse -Force -ErrorAction SilentlyContinue
        Expand-Archive $zip "$llmDir\$($p[3])" -Force
        Set-Installed $p[0] $p[2]; $fresh = $true
    }
    if (-not (Test-Installed $model $Cfg.local_llm_model_sha256)) {
        Say '  Downloading the model (about 6 GB)...'
        $f = Get-Download $Cfg.local_llm_model_url (Split-Path $model -Leaf) $Cfg.local_llm_model_sha256
        Stop-App LocalAI, llama-swap, llama-server
        Get-ChildItem "$llmDir\models\*.gguf" | Remove-Item -Force
        Move-Item $f $model -Force; Set-Installed $model $Cfg.local_llm_model_sha256; $fresh = $true
    }
    $conf = "healthCheckTimeout: 180`nmodels:`n  local:`n    name: `"$([IO.Path]::GetFileNameWithoutExtension($model))`"`n" +
        "    cmd: $server --host 127.0.0.1 --port `${PORT} -m $model -ngl 99 -c 8192 -fa on -ctk q8_0 -ctv q8_0 --jinja`n    ttl: 600`n"
    if ((Get-Content "$llmDir\config.yaml" -Raw -ErrorAction SilentlyContinue) -ne $conf) { Set-Content "$llmDir\config.yaml" $conf -NoNewline; $fresh = $true }
    $yield = ($Cfg.local_llm_yield_to -join "`r`n") + "`r`n"
    if ((Get-Content "$llmDir\yield.txt" -Raw -ErrorAction SilentlyContinue) -ne $yield) { Set-Content "$llmDir\yield.txt" $yield -NoNewline; Changed }
    $built = Get-Content "$llmDir\LocalAI.exe.sha256" -ErrorAction SilentlyContinue
    Build-CSharp "$Root\files\apps\LocalAI.cs" "$llmDir\LocalAI.exe"
    if ((Get-Content "$llmDir\LocalAI.exe.sha256") -ne $built) { $fresh = $true }
    if ($fresh) { Protect-Dir $llmDir; Stop-ScheduledTask 'Local AI' -ErrorAction SilentlyContinue; Stop-App LocalAI, llama-swap, llama-server; Changed }
    if (-not (Get-NetFirewallRule -Name 'my-console-local-llm' -ErrorAction SilentlyContinue)) {   # this network and the tailnet, before it first listens
        New-NetFirewallRule -Name 'my-console-local-llm' -DisplayName 'Local AI chat (LAN and Tailscale)' -Direction Inbound -Action Allow -Protocol TCP `
            -LocalPort 8080 -RemoteAddress LocalSubnet, 100.64.0.0/10 -Program $swap -Profile Any | Out-Null
        Add-Undo @{ fw = 'my-console-local-llm' }; Changed
    }
    Set-LogonTask 'Local AI' "$llmDir\LocalAI.exe" '' 60 -WorkDir $llmDir
    if (-not (Get-Process LocalAI -ErrorAction SilentlyContinue)) { try { Start-ScheduledTask 'Local AI' } catch { } }   # else it starts at sign-in
    if ($Run.Changed) { Note "Local AI chat: open http://$env:COMPUTERNAME`:8080/upstream/local/ on a laptop or phone (first reply takes ~20 s to load)" }
}
