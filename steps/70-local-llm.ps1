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

# Open WebUI on port 3000: a fuller chat page for the same model, with file tools the model can call (files_mcp.py:
# "Files" reads, "Files (write)" changes files, each turned on per chat). Both run in Python on the processor, never the
# graphics card, kept running by LocalAI.exe. The first person to open the page creates its admin account.
Step 'Local AI web page' {
    $py = "$llmDir\python\cpython-$($Cfg.local_llm_python)-windows-x86_64-none\python.exe"
    $services = "$llmDir\services.txt"
    function Stop-Web { Get-Process python -ErrorAction SilentlyContinue | Where-Object { $_.Path -like "$llmDir\*" } | Stop-Process -Force -ErrorAction SilentlyContinue }
    if (-not ($Cfg.local_llm -and $Cfg.local_llm_webui)) {
        if (Test-Path $services) { Remove-Item $services; Stop-Web; Changed }
        Skip 'off'; return
    }
    $uv = "$llmDir\uv\uv.exe"; $web = "$llmDir\webui"; $fresh = $false
    if (-not (Test-Installed $uv $Cfg.uv_sha256)) {
        Expand-Archive (Get-Download $Cfg.uv_url (Split-Path $Cfg.uv_url -Leaf) $Cfg.uv_sha256) "$llmDir\uv" -Force
        Set-Installed $uv $Cfg.uv_sha256
    }
    $env:UV_PYTHON_INSTALL_DIR = "$llmDir\python"; $env:UV_CACHE_DIR = "$Cache\uv"; $env:UV_NO_CONFIG = '1'
    if (-not (Test-Path $py)) { Exec $uv python install $Cfg.local_llm_python --no-bin --no-registry; Changed }
    $req = "$Root\files\llm\webui-requirements.txt"
    if (-not (Test-Installed $req (Get-Sha256 $req)) -or -not (Test-Path "$llmDir\python\*\Lib\site-packages\open_webui")) {
        Say '  Installing Open WebUI (about 1.5 GB)...'
        Stop-Web
        Exec $uv pip install --python $py --require-hashes --no-deps --break-system-packages -r $req
        Set-Installed $req (Get-Sha256 $req); $fresh = $true
    }
    foreach ($f in 'webui.py', 'files_mcp.py') {
        $old = Get-Content "$llmDir\$f" -Raw -ErrorAction SilentlyContinue
        Copy-Changed "$Root\files\llm\$f" "$llmDir\$f"
        if ((Get-Content "$llmDir\$f" -Raw) -ne $old) { $fresh = $true }
    }
    $primer = if (Test-Path "$Data\assets\llm\primer.md") { "$Data\assets\llm\primer.md" } else { "$Root\files\llm\primer.md" }
    Copy-Changed $primer "$llmDir\primer.md"
    $tools = ConvertTo-Json -Compress -Depth 5 @(
        @{ url = 'http://127.0.0.1:3001/mcp'; path = ''; type = 'mcp'; auth_type = 'none'; key = ''; config = @{ enable = $true }; info = @{ id = 'files'; name = 'Files'; description = 'Read files on the console' } },
        @{ url = 'http://127.0.0.1:3002/mcp'; path = ''; type = 'mcp'; auth_type = 'none'; key = ''; config = @{ enable = $true }; info = @{ id = 'files-write'; name = 'Files (write)'; description = 'Change files on the console (turn on per chat)' } })
    $envText = @"
DATA_DIR=$web
STATIC_DIR=$web\static
HF_HOME=$web\cache\hf
SENTENCE_TRANSFORMERS_HOME=$web\cache\st
OPENAI_API_BASE_URL=http://127.0.0.1:8080/v1
OPENAI_API_KEY=local
ENABLE_OLLAMA_API=false
DEFAULT_MODELS=local
DEFAULT_USER_ROLE=pending
DEFAULT_MODEL_METADATA={"toolIds":["server:mcp:files"]}
TOOL_SERVER_CONNECTIONS=$tools
ENABLE_VERSION_UPDATE_CHECK=false
ENABLE_COMMUNITY_SHARING=false
ENABLE_FOLLOW_UP_GENERATION=false
ENABLE_TAGS_GENERATION=false
ANONYMIZED_TELEMETRY=false
DO_NOT_TRACK=true
SCARF_NO_ANALYTICS=true
"@
    $roots = ($Cfg.local_llm_fs_roots -join "`r`n") + "`r`n"
    foreach ($f in @(@('webui.env', $envText), @('fs-roots.txt', $roots))) {
        if ((Get-Content "$llmDir\$($f[0])" -Raw -ErrorAction SilentlyContinue) -ne $f[1]) { Set-Content "$llmDir\$($f[0])" $f[1] -NoNewline; $fresh = $true }
    }
    if (-not (Get-NetFirewallRule -Name 'my-console-local-llm-web' -ErrorAction SilentlyContinue)) {   # this network and the tailnet, before it first listens
        New-NetFirewallRule -Name 'my-console-local-llm-web' -DisplayName 'Local AI web page (LAN and Tailscale)' -Direction Inbound -Action Allow -Protocol TCP `
            -LocalPort 3000 -RemoteAddress LocalSubnet, 100.64.0.0/10 -Program $py -Profile Any | Out-Null
        Add-Undo @{ fw = 'my-console-local-llm-web' }; Changed
    }
    Get-NetFirewallApplicationFilter -Program $py -ErrorAction SilentlyContinue | Get-NetFirewallRule | Where-Object Name -ne 'my-console-local-llm-web' | Remove-NetFirewallRule   # Windows' own, Public included
    New-Item -ItemType Directory $web -Force | Out-Null
    & icacls $web /grant "*$($User.Sid):(OI)(CI)M" /C /Q | Out-Null   # LocalAI.exe runs it as the console user
    $svc = "$py|`"$llmDir\webui.py`"`r`n$py|`"$llmDir\files_mcp.py`"`r`n"
    if ((Get-Content $services -Raw -ErrorAction SilentlyContinue) -ne $svc) { Set-Content $services $svc -NoNewline; $fresh = $true }
    if ($fresh) { Stop-Web; Changed }   # LocalAI.exe starts them again within seconds
    if ($Run.Changed) { Note "Local AI web page: open http://$env:COMPUTERNAME`:3000 on a laptop or phone; the first visitor creates the admin account" }
}
