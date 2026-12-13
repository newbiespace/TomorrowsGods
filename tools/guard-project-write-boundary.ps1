#Requires -Version 5.1
<#
.SYNOPSIS
    项目授权目录与外部写入硬门禁（TG-MAINT-03）。

.DESCRIPTION
    在任何写操作之前判定目标路径是否落在项目唯一授权写入根目录之内。
    规则来源：AGENTS.md §9「项目授权目录与外部写入硬门禁」。

    判定项：
      1. 授权根目录由 git rev-parse --show-toplevel 取得（失败时回退到 tools/ 的父目录）；
      2. 目标路径规范化为绝对路径后必须位于授权根之内（按目录分隔符做边界比较，
         防止 D:\GitHub\Tomorrow-s-Gods-evil 之类的同前缀逃逸）；
      3. 拒绝包含 `..` 段的路径（不做静默规范化，避免"非法路径被洗白"）；
      4. 拒绝 UNC 路径与设备路径（\\server\share、\\?\、\\.\）；
      5. 逐级检查授权根到目标之间的每一级已存在目录/文件是否含重解析点
         （junction / symlink / mount point），解析其最终物理路径，逃逸即 BLOCKED；
      6. 无法确认时一律 fail-closed（BLOCKED），不猜测放行。

    本脚本只读，不创建、不修改、不删除任何文件（含项目外文件）。

.PARAMETER Path
    待判定的一个或多个目标路径。可为绝对路径或相对授权根的相对路径。

.PARAMETER PathFile
    路径清单文件（JSON 数组，或每行一个路径）。用于批量审计。
    注意：`powershell -File` 不会把逗号分隔的参数拆成数组，批量场景请用本参数。

.PARAMETER RepoRoot
    显式指定授权根（默认自动识别）。仅用于测试或特殊排查。

.PARAMETER Json
    以 JSON 输出判定结果。

.EXAMPLE
    powershell -File tools/guard-project-write-boundary.ps1 -Path "unity-project/Logs/a.log"

.EXAMPLE
    powershell -File tools/guard-project-write-boundary.ps1 -Path "D:\TGWorkspace\x" -Json

.OUTPUTS
    退出码：全部 PASS = 0；任一 BLOCKED = 1；参数/环境错误 = 2。
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory = $false, Position = 0)]
    [string[]]$Path,

    [string]$PathFile,

    [string]$RepoRoot,

    [switch]$Json
)

$ErrorActionPreference = 'Stop'

$BlockCode = 'BLOCKED_EXTERNAL_PATH_NOT_AUTHORIZED'
$ReparseEscapeCode = 'BLOCKED_REPARSE_ESCAPE'
$ReparseUnknownCode = 'BLOCKED_REPARSE_UNRESOLVED'
$DotDotCode = 'BLOCKED_DOTDOT_SEGMENT'
$UncCode = 'BLOCKED_UNC_OR_DEVICE_PATH'
$InvalidCode = 'BLOCKED_INVALID_PATH'

function Get-NormalizedFullPath {
    param([string]$Value)
    $full = [System.IO.Path]::GetFullPath($Value)
    if ($full -match '^[A-Za-z]:\\$') { return $full }
    if ($full.Length -gt 3) { return $full.TrimEnd([char]'\', [char]'/') }
    return $full
}

function Get-AuthorizedRoot {
    param([string]$Explicit)

    if ($Explicit) {
        return (Get-NormalizedFullPath $Explicit)
    }

    $git = Get-Command git -ErrorAction SilentlyContinue
    if ($git) {
        $out = & git -C $PSScriptRoot rev-parse --show-toplevel 2>$null
        if ($LASTEXITCODE -eq 0 -and $out) {
            $candidate = @($out)[0]
            if ($candidate) { return (Get-NormalizedFullPath $candidate) }
        }
    }

    # 回退：tools/ 的父目录即仓库根（脚本固定位于 <root>/tools/ 下）。
    return (Get-NormalizedFullPath (Split-Path $PSScriptRoot -Parent))
}

function Test-IsInsideRoot {
    param([string]$Root, [string]$Candidate)

    if ($Candidate -ieq $Root) { return $true }

    $prefix = $Root
    if (-not $prefix.EndsWith('\')) { $prefix = $prefix + '\' }
    return $Candidate.StartsWith($prefix, [System.StringComparison]::OrdinalIgnoreCase)
}

function Test-HasDotDotSegment {
    param([string]$Value)
    foreach ($seg in ($Value -split '[\\/]')) {
        if ($seg -eq '..') { return $true }
    }
    return $false
}

function Test-IsUncOrDevice {
    param([string]$Value)
    if ($Value.StartsWith('\\')) { return $true }
    if ($Value -match '^[\\/]{2}[.?][\\/]') { return $true }
    return $false
}

function Get-ReparseTargetPath {
    param([string]$ItemPath)

    try {
        $item = Get-Item -LiteralPath $ItemPath -Force -ErrorAction Stop
    } catch {
        return $null
    }

    $targets = $null
    try { $targets = @($item.Target) } catch { $targets = $null }
    if (-not $targets -or $targets.Count -eq 0 -or -not $targets[0]) {
        # PS 5.1 对部分重解析点不暴露 Target，改用 cmd 的链接列表兜底。
        try {
            $parent = Split-Path $ItemPath -Parent
            $leaf = Split-Path $ItemPath -Leaf
            $lines = & cmd.exe /c dir /AL "$parent" 2>$null
            foreach ($line in @($lines)) {
                if ($line -match '\[(.+)\]$' -and $line -match [regex]::Escape($leaf)) {
                    return $Matches[1].Trim()
                }
            }
        } catch {
            return $null
        }
        return $null
    }

    $t = [string]$targets[0]
    if (-not [System.IO.Path]::IsPathRooted($t)) {
        $t = Join-Path (Split-Path $ItemPath -Parent) $t
    }
    return $t
}

function Resolve-PhysicalPath {
    param([string]$Value)

    $current = $Value
    for ($hop = 0; $hop -lt 8; $hop++) {
        $hit = $null
        foreach ($p in (Get-AncestorChain $current)) {
            $attr = $null
            try { $attr = (Get-Item -LiteralPath $p -Force -ErrorAction Stop).Attributes } catch { $attr = $null }
            if ($attr -and (($attr -band [System.IO.FileAttributes]::ReparsePoint) -ne 0)) {
                $hit = $p
                break
            }
        }
        if (-not $hit) { return $current }

        $target = Get-ReparseTargetPath $hit
        if (-not $target) { return $null }

        $resolvedTarget = $target
        if (-not [System.IO.Path]::IsPathRooted($resolvedTarget)) {
            $resolvedTarget = Join-Path (Split-Path $hit -Parent) $resolvedTarget
        }
        $resolvedTarget = Get-NormalizedFullPath $resolvedTarget

        $suffix = $current.Substring($hit.Length).TrimStart([char]'\', [char]'/')
        if ($suffix) { $current = Join-Path $resolvedTarget $suffix } else { $current = $resolvedTarget }
    }
    return $null
}

function Get-AncestorChain {
    param([string]$Value)

    # 从根到目标逐级列出"已存在"的路径（含目标本身，若存在）。
    $chain = [System.Collections.Generic.List[string]]::new()
    $rootPart = [System.IO.Path]::GetPathRoot($Value)
    if (-not $rootPart) { return $chain }

    $remainder = $Value.Substring($rootPart.Length)
    $segs = @($remainder -split '[\\/]' | Where-Object { $_ -ne '' })
    $cursor = $rootPart
    if ($chain.Count -eq 0 -and (Test-Path -LiteralPath $cursor)) { $chain.Add($cursor) }

    foreach ($seg in $segs) {
        $cursor = Join-Path $cursor $seg
        if (Test-Path -LiteralPath $cursor) {
            $chain.Add($cursor)
        } else {
            break
        }
    }
    return $chain
}

function Invoke-BoundaryCheck {
    param([string]$RawPath, [string]$Root)

    $result = [ordered]@{
        path      = $RawPath
        normalized = $null
        status    = 'PASS'
        reason    = ''
        insideRepo = $null
    }

    if ([string]::IsNullOrWhiteSpace($RawPath)) {
        $result.status = 'BLOCKED'
        $result.reason = $InvalidCode
        return [PSCustomObject]$result
    }

    $raw = $RawPath.Trim()

    if (Test-IsUncOrDevice $raw) {
        $result.status = 'BLOCKED'
        $result.reason = $UncCode
        return [PSCustomObject]$result
    }

    if (Test-HasDotDotSegment $raw) {
        # 不做静默规范化：含 .. 的路径一律拒绝，避免"非法路径被洗白为合法路径"。
        $result.status = 'BLOCKED'
        $result.reason = $DotDotCode
        try { $result.normalized = Get-NormalizedFullPath $raw } catch { }
        return [PSCustomObject]$result
    }

    try {
        if ([System.IO.Path]::IsPathRooted($raw)) {
            $full = Get-NormalizedFullPath $raw
        } else {
            $full = Get-NormalizedFullPath (Join-Path $Root $raw)
        }
    } catch {
        $result.status = 'BLOCKED'
        $result.reason = $InvalidCode
        return [PSCustomObject]$result
    }

    $result.normalized = $full

    if (-not (Test-IsInsideRoot -Root $Root -Candidate $full)) {
        $result.status = 'BLOCKED'
        $result.reason = $BlockCode
        $result.insideRepo = $false
        return [PSCustomObject]$result
    }

    $result.insideRepo = $true

    $physical = Resolve-PhysicalPath $full
    if (-not $physical) {
        $result.status = 'BLOCKED'
        $result.reason = $ReparseUnknownCode
        return [PSCustomObject]$result
    }

    if ($physical -ne $full) {
        $result.normalized = $physical
        if (-not (Test-IsInsideRoot -Root $Root -Candidate $physical)) {
            $result.status = 'BLOCKED'
            $result.reason = $ReparseEscapeCode
            $result.insideRepo = $false
            return [PSCustomObject]$result
        }
    }

    return [PSCustomObject]$result
}

# ---- main ----

$targets = [System.Collections.Generic.List[string]]::new()
if ($Path) {
    foreach ($item in $Path) {
        if (-not [string]::IsNullOrWhiteSpace($item)) { $targets.Add($item) }
    }
}
if ($PathFile) {
    if (-not (Test-Path -LiteralPath $PathFile)) {
        Write-Error ("路径清单文件不存在：" + $PathFile)
        exit 2
    }
    $content = [System.IO.File]::ReadAllText($PathFile)
    $trimmed = $content.Trim()
    if ($trimmed.StartsWith('[')) {
        # PS 5.1 的 ConvertFrom-Json 对顶层数组返回单个 Object[]（不会自动枚举），
        # 必须显式判断类型，否则会被当成一条拼接字符串。
        $parsed = $trimmed | ConvertFrom-Json
        if ($parsed -is [System.Array]) {
            foreach ($entry in $parsed) {
                if (-not [string]::IsNullOrWhiteSpace([string]$entry)) { $targets.Add([string]$entry) }
            }
        } elseif (-not [string]::IsNullOrWhiteSpace([string]$parsed)) {
            $targets.Add([string]$parsed)
        }
    } else {
        foreach ($line in ($content -split "`r?`n")) {
            if (-not [string]::IsNullOrWhiteSpace($line)) { $targets.Add($line.Trim()) }
        }
    }
}
if ($targets.Count -eq 0) {
    Write-Error '未提供任何待判定路径（-Path 或 -PathFile 至少给一个）。'
    exit 2
}

try {
    $authorizedRoot = Get-AuthorizedRoot $RepoRoot
} catch {
    Write-Error ("无法确定授权根目录：" + $_.Exception.Message)
    exit 2
}

if (-not (Test-Path -LiteralPath $authorizedRoot)) {
    Write-Error ("授权根目录不存在：" + $authorizedRoot)
    exit 2
}

# 授权根自身若位于重解析点之后，必须以最终物理路径作为比较基准，否则所有判定都会误报逃逸。
$rootPhysical = Resolve-PhysicalPath $authorizedRoot
if (-not $rootPhysical) {
    Write-Error ("授权根的重解析点无法解析，拒绝放行：" + $authorizedRoot)
    exit 2
}
$authorizedRoot = $rootPhysical

$results = [System.Collections.Generic.List[object]]::new()
foreach ($p in $targets) {
    $results.Add((Invoke-BoundaryCheck -RawPath $p -Root $authorizedRoot))
}

$blocked = @($results | Where-Object { $_.status -ne 'PASS' })
$verdict = if ($blocked.Count -eq 0) { 'PASS' } else { 'BLOCKED' }

if ($Json) {
    [ordered]@{
        schema        = 'tg.write-boundary.v1'
        authorizedRoot = $authorizedRoot
        verdict       = $verdict
        checked       = $results.Count
        blocked       = $blocked.Count
        results       = @($results)
    } | ConvertTo-Json -Depth 6
} else {
    Write-Host ("授权写入根：" + $authorizedRoot)
    foreach ($r in $results) {
        if ($r.status -eq 'PASS') {
            Write-Host ("PASS     " + $r.normalized)
        } else {
            Write-Host ("BLOCKED  " + $r.reason + "  " + $r.path)
        }
    }
    Write-Host ("BOUNDARY: " + $verdict + "  (checked=" + $results.Count + ", blocked=" + $blocked.Count + ")")
}

if ($blocked.Count -gt 0) { exit 1 }
exit 0
