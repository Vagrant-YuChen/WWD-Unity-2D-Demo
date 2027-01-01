# 极简本地静态服务器（零依赖，仅用 .NET TcpListener），用于本地运行 Unity WebGL 打包。
# 为什么需要它：浏览器禁止在 file:// 下 fetch .unityweb 等文件（CORS/协议限制），
# Unity WebGL 必须通过 http:// 提供，双击 index.html 是打不开的。
#
# 用法（在本脚本所在目录，也就是项目根目录）：
#   powershell -ExecutionPolicy Bypass -File .\serve-webgl.ps1
# 然后浏览器打开： http://localhost:8000/
# 需要换端口： powershell -ExecutionPolicy Bypass -File .\serve-webgl.ps1 -Port 8080

param(
    [int]$Port = 8000,
    [string]$Root = (Join-Path $PSScriptRoot "Builds\WebGL")
)

$ErrorActionPreference = "Stop"

if (-not (Test-Path $Root)) {
    Write-Host "找不到 WebGL 目录: $Root" -ForegroundColor Red
    exit 1
}
$Root = (Resolve-Path $Root).Path

$mime = @{
    ".html" = "text/html; charset=utf-8"
    ".htm"  = "text/html; charset=utf-8"
    ".js"   = "application/javascript"
    ".mjs"  = "application/javascript"
    ".css"  = "text/css"
    ".json" = "application/json"
    ".wasm" = "application/wasm"
    ".png"  = "image/png"
    ".jpg"  = "image/jpeg"
    ".jpeg" = "image/jpeg"
    ".gif"  = "image/gif"
    ".svg"  = "image/svg+xml"
    ".ico"  = "image/x-icon"
    ".unityweb" = "application/octet-stream"
    ".data" = "application/octet-stream"
    ".mem"  = "application/octet-stream"
}

$listener = [System.Net.Sockets.TcpListener]::new([System.Net.IPAddress]::Loopback, $Port)
$listener.Start()
Write-Host "WebGL 本地服务器已启动：" -ForegroundColor Green
Write-Host "  根目录: $Root"
Write-Host "  打开:   http://localhost:$Port/" -ForegroundColor Cyan
Write-Host "按 Ctrl+C 停止。" -ForegroundColor Yellow

function Send-Response($stream, [int]$status, [string]$statusText, [byte[]]$body, [string]$contentType) {
    $header = "HTTP/1.1 $status $statusText`r`n" +
              "Content-Type: $contentType`r`n" +
              "Content-Length: $($body.Length)`r`n" +
              "Connection: close`r`n" +
              "Cache-Control: no-store`r`n" +
              "`r`n"
    $headerBytes = [System.Text.Encoding]::ASCII.GetBytes($header)
    $stream.Write($headerBytes, 0, $headerBytes.Length)
    if ($body.Length -gt 0) { $stream.Write($body, 0, $body.Length) }
    $stream.Flush()
}

while ($true) {
    $client = $listener.AcceptTcpClient()
    try {
        $stream = $client.GetStream()
        $stream.ReadTimeout = 5000

        # 读取请求头（读到空行）
        $reader = [System.IO.StreamReader]::new($stream, [System.Text.Encoding]::ASCII, $false, 1024, $true)
        $requestLine = $reader.ReadLine()
        if ([string]::IsNullOrWhiteSpace($requestLine)) { $client.Close(); continue }
        while (($line = $reader.ReadLine()) -ne $null -and $line -ne "") { }

        $parts = $requestLine.Split(" ")
        $method = $parts[0]
        $rawPath = $parts[1]
        $pathOnly = ($rawPath -split "\?")[0]
        $pathOnly = [System.Uri]::UnescapeDataString($pathOnly)
        if ($pathOnly -eq "/" -or $pathOnly -eq "") { $pathOnly = "/index.html" }

        $relative = $pathOnly.TrimStart("/").Replace("/", [System.IO.Path]::DirectorySeparatorChar)
        $fullPath = Join-Path $Root $relative
        $fullPath = [System.IO.Path]::GetFullPath($fullPath)

        if (-not $fullPath.StartsWith($Root, [System.StringComparison]::OrdinalIgnoreCase)) {
            Send-Response $stream 403 "Forbidden" ([byte[]]::new(0)) "text/plain"
        }
        elseif (-not (Test-Path $fullPath -PathType Leaf)) {
            $body = [System.Text.Encoding]::UTF8.GetBytes("404 Not Found: $pathOnly")
            Send-Response $stream 404 "Not Found" $body "text/plain; charset=utf-8"
            Write-Host "404 $pathOnly" -ForegroundColor DarkYellow
        }
        else {
            $ext = [System.IO.Path]::GetExtension($fullPath).ToLowerInvariant()
            $ct = if ($mime.ContainsKey($ext)) { $mime[$ext] } else { "application/octet-stream" }
            $bytes = [System.IO.File]::ReadAllBytes($fullPath)
            if ($method -eq "HEAD") {
                $header = "HTTP/1.1 200 OK`r`nContent-Type: $ct`r`nContent-Length: $($bytes.Length)`r`nConnection: close`r`n`r`n"
                $hb = [System.Text.Encoding]::ASCII.GetBytes($header)
                $stream.Write($hb, 0, $hb.Length); $stream.Flush()
            } else {
                Send-Response $stream 200 "OK" $bytes $ct
            }
            Write-Host "200 $pathOnly ($($bytes.Length) bytes)" -ForegroundColor DarkGray
        }
    } catch {
        Write-Host "请求处理出错: $($_.Exception.Message)" -ForegroundColor Red
    } finally {
        try { $client.Close() } catch {}
    }
}
