<#
.SYNOPSIS
    HyperClip New Canva Renderer: Split-Hook Top Layout (9:16)
    Replicates the exact layout from "1110 (1)(1).mp4".
    Dynamically resolves and applies the exact YouTube thumbnail as the top visual hook!
#>

param(
    [Parameter(Mandatory=$true)]
    [string]$MainVideo,

    [Parameter(Mandatory=$false)]
    [string]$HookImage = "",

    [Parameter(Mandatory=$false)]
    [string]$CustomBackground = "",

    [Parameter(Mandatory=$false)]
    [string]$SubtitleText = "",

    [Parameter(Mandatory=$false)]
    [double]$Duration = 0,

    [Parameter(Mandatory=$false)]
    [string]$Output = "output_canva.mp4",

    [Parameter(Mandatory=$false)]
    [ValidateSet("720p", "1080p")]
    [string]$Resolution = "720p",

    [Parameter(Mandatory=$false)]
    [int]$Fps = 30,

    [Parameter(Mandatory=$false)]
    [string]$BannerColor = "#30A552",

    [Parameter(Mandatory=$false)]
    [switch]$UseGpu
)

$ErrorActionPreference = "Stop"

# 1. Verify FFmpeg
$ffmpeg = (Get-Command ffmpeg -ErrorAction SilentlyContinue).Source
if (-not $ffmpeg) {
    $cand = "D:\HyperClip\HyperClip-TestCustomer-20260616-224538\app\_internal\resources\ffmpeg\bin\ffmpeg_real.exe"
    if (Test-Path $cand) { $ffmpeg = $cand } else {
        Write-Error "FFmpeg not found in PATH or HyperClip installation."
        exit 1
    }
}

if (-not (Test-Path $MainVideo)) {
    Write-Error "Main video not found: $MainVideo"
    exit 1
}

# 2. Dimensions calculation
if ($Resolution -eq "1080p") {
    $CW = 1080; $CH = 1920
    $HookW = 972; $HookH = 548; $HookX = 54; $HookY = 108
    $MainW = 1080; $MainH = 608; $MainX = 0; $MainY = 656
    $SubW = 1080; $SubH = 136; $SubX = 0; $SubY = 1128
    $FontSize = 40
} else {
    $CW = 720; $CH = 1280
    $HookW = 648; $HookH = 365; $HookX = 36; $HookY = 72
    $MainW = 720; $MainH = 405; $MainX = 0; $MainY = 437
    $SubW = 720; $SubH = 91; $SubX = 0; $SubY = 750
    $FontSize = 26
}

# 3. Dynamic YouTube Thumbnail Resolution
$tempThumbCreated = $false
$selectedHook = $HookImage

if (-not $selectedHook -or -not (Test-Path $selectedHook)) {
    Write-Host "[1/3] Resolving YouTube Thumbnail dynamically..." -ForegroundColor Yellow
    $videoFn = [System.IO.Path]::GetFileName($MainVideo)
    $videoDir = [System.IO.Path]::GetDirectoryName($MainVideo)
    $vid = $null

    if ($videoFn -match '([a-zA-Z0-9_-]{11})') {
        $vid = $matches[1]
        Write-Host "      Detected YouTube Video ID: $vid" -ForegroundColor Cyan
    }

    if ($vid) {
        # Tier 1: Search HyperClip local thumbnail cache
        $mediaSearchPaths = @(
            "D:\HyperClip\HyperClip-TestCustomer-20260616-224538\HyperClip-Data\media",
            "D:\HyperClip\HyperClip-Data\media",
            "D:\HyperClip\HyperClipB-Data\media"
        )
        foreach ($msp in $mediaSearchPaths) {
            if (Test-Path $msp) {
                $cached = Get-ChildItem -Path $msp -Recurse -Filter "$vid.*" -ErrorAction SilentlyContinue |
                    Where-Object { $_.FullName -like "*thumbnails*" -and ($_.Extension -in @(".jpg", ".png", ".webp")) } |
                    Select-Object -First 1
                if ($cached) {
                    $selectedHook = $cached.FullName
                    Write-Host "      Found in HyperClip Cache: $selectedHook" -ForegroundColor Green
                    break
                }
            }
        }

        # Tier 2: Check alongside the video file
        if (-not $selectedHook) {
            foreach ($ext in @(".jpg", ".png", ".webp")) {
                $cand = Join-Path $videoDir "$vid$ext"
                if (Test-Path $cand) {
                    $selectedHook = $cand
                    Write-Host "      Found alongside video: $selectedHook" -ForegroundColor Green
                    break
                }
            }
        }

        # Tier 3: Fetch directly from YouTube CDN
        if (-not $selectedHook) {
            Write-Host "      Fetching from YouTube CDN..." -ForegroundColor Yellow
            $cdnUrls = @(
                "https://i.ytimg.com/vi/$vid/maxresdefault.jpg",
                "https://i.ytimg.com/vi/$vid/sddefault.jpg",
                "https://i.ytimg.com/vi/$vid/hqdefault.jpg"
            )
            $tempFile = [System.IO.Path]::Combine([System.IO.Path]::GetTempPath(), "yt_thumb_${vid}_" + [System.Guid]::NewGuid().ToString("N") + ".jpg")
            foreach ($u in $cdnUrls) {
                try {
                    Invoke-WebRequest -Uri $u -OutFile $tempFile -TimeoutSec 4 -ErrorAction Stop
                    if ((Test-Path $tempFile) -and (Get-Item $tempFile).Length -gt 2000) {
                        $selectedHook = $tempFile
                        $tempThumbCreated = $true
                        Write-Host "      Downloaded from YouTube: $u" -ForegroundColor Green
                        break
                    }
                } catch {}
            }
        }
    }

    # Tier 4: Fallback to video frame if no thumbnail could be resolved
    if (-not $selectedHook -or -not (Test-Path $selectedHook)) {
        Write-Host "      Fallback: Extracting representative frame from video..." -ForegroundColor Yellow
        $tempFile = [System.IO.Path]::Combine([System.IO.Path]::GetTempPath(), "hook_frame_" + [System.Guid]::NewGuid().ToString("N") + ".png")
        & $ffmpeg -y -ss 00:00:02 -i "$MainVideo" -vframes 1 -vf "scale=${HookW}:${HookH}:force_original_aspect_ratio=increase,crop=${HookW}:${HookH}" "$tempFile" 2>$null
        $selectedHook = $tempFile
        $tempThumbCreated = $true
    }
}

Write-Host "==========================================================" -ForegroundColor Cyan
Write-Host "   HYPERCLIP CANVA RENDERER: SPLIT-HOOK TOP (9:16)" -ForegroundColor Cyan
Write-Host "==========================================================" -ForegroundColor Cyan
Write-Host " Canvas Size : $CW x $CH ($Resolution, $Fps fps)"
Write-Host " Main Video  : $MainVideo"
Write-Host " Hook Thumb  : $selectedHook"
if ($Duration -gt 0) { Write-Host " Duration    : $Duration s (Preview mode)" }
$bgSource = if ($CustomBackground -and (Test-Path $CustomBackground)) {
    Write-Host " Canva BG    : Custom ($CustomBackground) [Mode 2: Smart-Scaled]" -ForegroundColor Magenta
    $CustomBackground
} else {
    Write-Host " Canva BG    : Default YouTube Thumbnail [Mode 1: Smart-Scaled]" -ForegroundColor Green
    $selectedHook
}

Write-Host " Output      : $Output"
Write-Host ""

# 4. Construct Filter Complex
$encoder = if ($UseGpu) { "h264_nvenc" } else { "libx264" }

# Base layout filter: Smart Scale (Aspect-Fill Cover via increase + crop) - Sharp, No Blur
$fc = "[2:v]scale=${CW}:${CH}:force_original_aspect_ratio=increase,crop=${CW}:${CH}[bg]; " +
      "[1:v]scale=${HookW}:${HookH}[hook]; " +
      "[0:v]scale=${MainW}:${MainH}[main]; " +
      "[bg][hook]overlay=${HookX}:${HookY}:eof_action=repeat[tmp1]; " +
      "[tmp1][main]overlay=${MainX}:${MainY}:eof_action=repeat[tmp2]"

# If subtitle text provided, overlay text onto banner; otherwise keep native video subtitles
if ($SubtitleText) {
    $escapedText = $SubtitleText -replace "'", "" -replace ":", "\:" -replace "%", "\%"
    $fc += "; color=c=${BannerColor}:s=${SubW}x${SubH}[banner]; " +
           "[tmp2][banner]overlay=${SubX}:${SubY}:shortest=1[v_sub]; " +
           "[v_sub]drawtext=font='MS Gothic':text='${escapedText}':fontcolor=white:fontsize=${FontSize}:borderw=4:bordercolor=black:x=(w-text_w)/2:y=${SubY}+(${SubH}-text_h)/2[v_out]"
} else {
    $fc += "; [tmp2]copy[v_out]"
}

Write-Host "[2/3] Executing FFmpeg Render Pipeline..." -ForegroundColor Yellow

$cmdArgs = @(
    "-hide_banner",
    "-y"
)

if ($Duration -gt 0) {
    $cmdArgs += @("-t", $Duration.ToString())
}

$cmdArgs += @(
    "-i", $MainVideo,
    "-loop", "1",
    "-i", $selectedHook,
    "-loop", "1",
    "-i", $bgSource,
    "-filter_complex", $fc,
    "-map", "[v_out]",
    "-map", "0:a?",
    "-c:v", $encoder,
    "-preset", "fast",
    "-r", $Fps,
    "-pix_fmt", "yuv420p",
    "-c:a", "aac",
    "-b:a", "192k",
    "-shortest",
    "-movflags", "+faststart",
    $Output
)

& $ffmpeg @cmdArgs

if ($LASTEXITCODE -eq 0 -and (Test-Path $Output)) {
    Write-Host "[3/3] Render complete successfully!" -ForegroundColor Green
    $fi = Get-Item $Output
    Write-Host " Output file: $($fi.FullName) ($([Math]::Round($fi.Length / 1MB, 2)) MB)" -ForegroundColor Green
} else {
    Write-Host "[FAIL] Render failed with exit code $LASTEXITCODE" -ForegroundColor Red
}

# Clean up temp thumbnail if downloaded
if ($tempThumbCreated -and (Test-Path $selectedHook)) {
    Remove-Item $selectedHook -Force -ErrorAction SilentlyContinue
}
