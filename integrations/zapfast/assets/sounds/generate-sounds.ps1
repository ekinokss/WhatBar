#requires -Version 7.0
<#
.SYNOPSIS
Generate WhatBar's original notification sounds.

.DESCRIPTION
This script synthesizes two PCM WAV files from sine tones and envelopes. It
does not read, sample, resample or derive from Pidgin or any third-party
recording.

- receive.wav: stereo, 22050 Hz, 16-bit, two soft bell-like notes.
- alert.wav: mono, 22050 Hz, 16-bit, three short rising pulses.

Output is deterministic for a given script version.
#>
[CmdletBinding()]
param(
    [string]$OutputDirectory = $PSScriptRoot
)

$ErrorActionPreference = 'Stop'
$sampleRate = 22050

function Write-PcmWav {
    param(
        [Parameter(Mandatory = $true)][string]$Path,
        [Parameter(Mandatory = $true)][int]$Channels,
        [Parameter(Mandatory = $true)][double[]]$Samples
    )
    if ($Channels -ne 1 -and $Channels -ne 2) { throw 'Only mono and stereo are supported' }
    $dataBytes = $Samples.Length * 2
    $stream = [System.IO.File]::Open($Path, [System.IO.FileMode]::Create, [System.IO.FileAccess]::Write)
    try {
        $writer = New-Object System.IO.BinaryWriter($stream)
        $writer.Write([System.Text.Encoding]::ASCII.GetBytes('RIFF'))
        $writer.Write([int](36 + $dataBytes))
        $writer.Write([System.Text.Encoding]::ASCII.GetBytes('WAVE'))
        $writer.Write([System.Text.Encoding]::ASCII.GetBytes('fmt '))
        $writer.Write([int]16)
        $writer.Write([int16]1)
        $writer.Write([int16]$Channels)
        $writer.Write([int]$sampleRate)
        $writer.Write([int]($sampleRate * $Channels * 2))
        $writer.Write([int16]($Channels * 2))
        $writer.Write([int16]16)
        $writer.Write([System.Text.Encoding]::ASCII.GetBytes('data'))
        $writer.Write([int]$dataBytes)
        foreach ($sample in $Samples) {
            $clamped = [Math]::Max(-1.0, [Math]::Min(1.0, $sample))
            $writer.Write([int16][Math]::Round($clamped * 32767.0))
        }
        $writer.Flush()
    } finally {
        $stream.Dispose()
    }
}

function Add-Tone {
    param(
        [Parameter(Mandatory = $true)][double[]]$Buffer,
        [Parameter(Mandatory = $true)][int]$Channels,
        [Parameter(Mandatory = $true)][double]$StartSeconds,
        [Parameter(Mandatory = $true)][double]$DurationSeconds,
        [Parameter(Mandatory = $true)][double]$Frequency,
        [Parameter(Mandatory = $true)][double]$Amplitude,
        [double]$Pan = 0.0,
        [double]$Harmonic = 0.12
    )
    $start = [int][Math]::Round($StartSeconds * $sampleRate)
    $count = [int][Math]::Round($DurationSeconds * $sampleRate)
    $leftGain = 1.0 - [Math]::Max(0.0, $Pan)
    $rightGain = 1.0 + [Math]::Min(0.0, $Pan)
    for ($i = 0; $i -lt $count; $i++) {
        $t = $i / [double]$sampleRate
        $attack = [Math]::Min(1.0, $t / 0.008)
        $decay = [Math]::Exp(-5.5 * $t / $DurationSeconds)
        $envelope = $attack * $decay
        $value = $Amplitude * $envelope * (
            [Math]::Sin(2.0 * [Math]::PI * $Frequency * $t) +
            $Harmonic * [Math]::Sin(2.0 * [Math]::PI * $Frequency * 2.0 * $t)
        )
        $index = ($start + $i) * $Channels
        if ($Channels -eq 1) {
            $Buffer[$index] += $value
        } else {
            $Buffer[$index] += $value * $leftGain
            $Buffer[$index + 1] += $value * $rightGain
        }
    }
}

if (-not (Test-Path -LiteralPath $OutputDirectory)) {
    New-Item -ItemType Directory -Force -Path $OutputDirectory | Out-Null
}

# Receive: a gentle two-note bell, stereo with a subtle width.
$receiveSeconds = 0.62
$receive = New-Object double[] ([int]($receiveSeconds * $sampleRate) * 2)
Add-Tone -Buffer $receive -Channels 2 -StartSeconds 0.015 -DurationSeconds 0.30 -Frequency 1046.50 -Amplitude 0.30 -Pan -0.18
Add-Tone -Buffer $receive -Channels 2 -StartSeconds 0.225 -DurationSeconds 0.34 -Frequency 1318.51 -Amplitude 0.26 -Pan 0.18
Add-Tone -Buffer $receive -Channels 2 -StartSeconds 0.225 -DurationSeconds 0.34 -Frequency 659.25 -Amplitude 0.10 -Pan 0.0 -Harmonic 0.0

# Alert: three short rising pulses, mono.
$alertSeconds = 0.525
$alert = New-Object double[] ([int]($alertSeconds * $sampleRate))
Add-Tone -Buffer $alert -Channels 1 -StartSeconds 0.010 -DurationSeconds 0.105 -Frequency 880.00 -Amplitude 0.34 -Harmonic 0.08
Add-Tone -Buffer $alert -Channels 1 -StartSeconds 0.175 -DurationSeconds 0.105 -Frequency 1174.66 -Amplitude 0.34 -Harmonic 0.08
Add-Tone -Buffer $alert -Channels 1 -StartSeconds 0.340 -DurationSeconds 0.135 -Frequency 1567.98 -Amplitude 0.32 -Harmonic 0.08

$receivePath = Join-Path $OutputDirectory 'receive.wav'
$alertPath = Join-Path $OutputDirectory 'alert.wav'
Write-PcmWav -Path $receivePath -Channels 2 -Samples $receive
Write-PcmWav -Path $alertPath -Channels 1 -Samples $alert

Write-Output "receive=$receivePath sha256=$((Get-FileHash $receivePath -Algorithm SHA256).Hash) bytes=$((Get-Item $receivePath).Length)"
Write-Output "alert=$alertPath sha256=$((Get-FileHash $alertPath -Algorithm SHA256).Hash) bytes=$((Get-Item $alertPath).Length)"
