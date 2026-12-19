<#
.SYNOPSIS
    Turn the Markdown documentation into one HTML file for the release zip.

.DESCRIPTION
    Writes -OutputFile. The file name is the package name, for example dkim-exchange-3.5.4.6.html.
    Operator pages under docs and SECURITY.md are included.
    Left out: wiki chrome files that start with an underscore, code-review, Changelog, and any file whose name contains Test.
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Source,
    [Parameter(Mandatory)][string]$OutputFile
)

$ErrorActionPreference = 'Stop'

$order = @(
    'docs\Home.md',
    'docs\Supported-Versions.md',
    'docs\Requirements.md',
    'docs\Installation.md',
    'docs\Uninstalling.md',
    'docs\Updating-Upgrading.md',
    'docs\Configuration.md',
    'docs\Troubleshooting.md',
    'docs\Contributing.md',
    'SECURITY.md'
) | Where-Object {
    $name = [IO.Path]::GetFileName($_)
    $_ -notlike '*\code-review\*' -and
        $name -notlike 'Changelog*' -and
        $name -notlike '*Test*'
}

function Get-PageId([string]$relativePath) {
    $name = [IO.Path]::GetFileNameWithoutExtension($relativePath)
    if ($name -eq 'SECURITY') { $name = 'Security' }
    return ($name.ToLowerInvariant() -replace '[^a-z0-9]+', '-').Trim('-')
}

function Convert-DocLink([string]$url) {
    if ($url -match '^(https?:|mailto:)') { return $url }
    if ($url.StartsWith('#')) { return $url }
    $path = ($url -split '#')[0].Replace('\', '/').TrimStart('./')
    while ($path.StartsWith('../')) { $path = $path.Substring(3) }
    if ($path -notmatch '\.md$') { return $url }
    $fragment = ''
    if ($url.Contains('#')) { $fragment = '#' + ($url -split '#', 2)[1] }
    return ('#' + (Get-PageId $path) + $fragment)
}

function Get-DocAnchor([string]$text) {
    $plain = [regex]::Replace($text, '<[^>]+>', '')
    $plain = $plain.ToLowerInvariant()
    $plain = [regex]::Replace($plain, '[^a-z0-9\s-]', '')
    return ([regex]::Replace($plain, '\s+', '-')).Trim('-')
}

function Convert-ImageSource([string]$url) {
    return $url
}

function ConvertTo-DocInline([string]$text) {
    $parts = [regex]::Split($text, '(`[^`]+`)')
    $html = New-Object System.Text.StringBuilder
    foreach ($part in $parts) {
        if ($part.StartsWith('`') -and $part.EndsWith('`') -and $part.Length -ge 2) {
            $code = [System.Net.WebUtility]::HtmlEncode($part.Substring(1, $part.Length - 2))
            [void]$html.Append("<code>$code</code>")
            continue
        }

        $encoded = [System.Net.WebUtility]::HtmlEncode($part)
        $encoded = [regex]::Replace($encoded, '!\[([^\]]*)\]\(([^)]+)\)', {
            param($m)
            $alt = $m.Groups[1].Value
            $src = Convert-ImageSource ([System.Net.WebUtility]::HtmlDecode($m.Groups[2].Value))
            $src = [System.Net.WebUtility]::HtmlEncode($src)
            return "<img alt=""$alt"" src=""$src"">"
        })
        $encoded = [regex]::Replace($encoded, '\[([^\]]+)\]\(([^)]+)\)', {
            param($m)
            $label = $m.Groups[1].Value
            $href = Convert-DocLink ([System.Net.WebUtility]::HtmlDecode($m.Groups[2].Value))
            $href = [System.Net.WebUtility]::HtmlEncode($href)
            return "<a href=""$href"">$label</a>"
        })
        $encoded = [regex]::Replace($encoded, '\*\*([^*]+)\*\*', '<strong>$1</strong>')
        $encoded = [regex]::Replace($encoded, '(?<![*\w])\*([^*]+)\*(?!\*)', '<em>$1</em>')
        [void]$html.Append($encoded)
    }
    return $html.ToString()
}

function ConvertTo-DocBody([string]$markdown) {
    $lines = [regex]::Split($markdown, '\r?\n')
    $body = New-Object System.Text.StringBuilder
    $paragraph = New-Object System.Collections.Generic.List[string]
    $listStack = New-Object System.Collections.Generic.List[string]
    $inCode = $false
    $code = New-Object System.Text.StringBuilder
    $table = $null

    foreach ($line in $lines) {
        if ($inCode) {
            if ($line.TrimEnd() -eq '```') {
                $inCode = $false
                $escaped = [System.Net.WebUtility]::HtmlEncode($code.ToString().TrimEnd())
                [void]$body.AppendLine("<pre><code>$escaped</code></pre>")
                $code.Clear()
            }
            else {
                [void]$code.AppendLine($line)
            }
            continue
        }

        if ($line.StartsWith('```')) {
            if ($paragraph.Count -gt 0) {
                [void]$body.AppendLine('<p>' + (ConvertTo-DocInline (($paragraph -join ' ').Trim())) + '</p>')
                $paragraph.Clear()
            }
            while ($listStack.Count -gt 0) {
                [void]$body.AppendLine('</' + $listStack[$listStack.Count - 1] + '>')
                $listStack.RemoveAt($listStack.Count - 1)
            }
            $inCode = $true
            continue
        }

        if ($line -match '^\s*\|') {
            if ($line -match '^\s*\|?\s*:?-{3,}') { continue }
            if ($null -eq $table) { $table = New-Object System.Collections.Generic.List[object] }
            $table.Add(@($line.Trim().Trim('|') -split '\|'))
            continue
        }

        if ($null -ne $table) {
            [void]$body.AppendLine('<table>')
            for ($i = 0; $i -lt $table.Count; $i++) {
                $tag = if ($i -eq 0) { 'th' } else { 'td' }
                $cells = foreach ($cell in $table[$i]) { "<$tag>" + (ConvertTo-DocInline $cell.Trim()) + "</$tag>" }
                [void]$body.AppendLine('<tr>' + ($cells -join '') + '</tr>')
            }
            [void]$body.AppendLine('</table>')
            $table = $null
        }

        if ([string]::IsNullOrWhiteSpace($line)) {
            if ($paragraph.Count -gt 0) {
                [void]$body.AppendLine('<p>' + (ConvertTo-DocInline (($paragraph -join ' ').Trim())) + '</p>')
                $paragraph.Clear()
            }
            while ($listStack.Count -gt 0) {
                [void]$body.AppendLine('</' + $listStack[$listStack.Count - 1] + '>')
                $listStack.RemoveAt($listStack.Count - 1)
            }
            continue
        }

        $trimmed = $line.Trim()
        if ($trimmed.StartsWith('<') -and $trimmed.EndsWith('>')) {
            $rewritten = [regex]::Replace($trimmed, '(src\s*=\s*[''"])([^''"]+)([''"])', {
                param($m)
                $src = Convert-ImageSource $m.Groups[2].Value
                return $m.Groups[1].Value + $src + $m.Groups[3].Value
            })
            [void]$body.AppendLine($rewritten)
            continue
        }

        if ($line -match '^(#{1,6})\s+(.*)$') {
            if ($paragraph.Count -gt 0) {
                [void]$body.AppendLine('<p>' + (ConvertTo-DocInline (($paragraph -join ' ').Trim())) + '</p>')
                $paragraph.Clear()
            }
            $level = $Matches[1].Length
            $heading = $Matches[2].Trim()
            $id = Get-DocAnchor $heading
            [void]$body.AppendLine("<h$level id=""$id"">" + (ConvertTo-DocInline $heading) + "</h$level>")
            continue
        }

        if ($line -match '^(\s*)([-*]|\d+\.)\s+(.*)$') {
            if ($paragraph.Count -gt 0) {
                [void]$body.AppendLine('<p>' + (ConvertTo-DocInline (($paragraph -join ' ').Trim())) + '</p>')
                $paragraph.Clear()
            }
            $indent = [math]::Floor($Matches[1].Length / 2)
            $kind = if ($Matches[2] -eq '-' -or $Matches[2] -eq '*') { 'ul' } else { 'ol' }
            while ($listStack.Count -gt ($indent + 1)) {
                [void]$body.AppendLine('</' + $listStack[$listStack.Count - 1] + '>')
                $listStack.RemoveAt($listStack.Count - 1)
            }
            while ($listStack.Count -le $indent) {
                $listStack.Add($kind)
                [void]$body.AppendLine("<$kind>")
            }
            [void]$body.AppendLine('<li>' + (ConvertTo-DocInline $Matches[3]) + '</li>')
            continue
        }

        while ($listStack.Count -gt 0) {
            [void]$body.AppendLine('</' + $listStack[$listStack.Count - 1] + '>')
            $listStack.RemoveAt($listStack.Count - 1)
        }
        $paragraph.Add($line)
    }

    if ($paragraph.Count -gt 0) {
        [void]$body.AppendLine('<p>' + (ConvertTo-DocInline (($paragraph -join ' ').Trim())) + '</p>')
    }
    return $body.ToString()
}

$sections = New-Object System.Text.StringBuilder
$nav = New-Object System.Text.StringBuilder
foreach ($relative in $order) {
    $path = Join-Path $Source $relative
    if (-not (Test-Path $path)) { throw "Missing documentation file: $relative" }
    $id = Get-PageId $relative
    $label = [IO.Path]::GetFileNameWithoutExtension($relative) -replace '-', ' '
    [void]$nav.Append("<a href=""#$id"">$label</a>")
    $markdown = Get-Content $path -Raw
    [void]$sections.AppendLine("<section id=""$id"">")
    [void]$sections.AppendLine((ConvertTo-DocBody $markdown))
    [void]$sections.AppendLine('</section>')
}

$title = [IO.Path]::GetFileNameWithoutExtension($OutputFile)
$html = @"
<!DOCTYPE html>
<html lang="en">
<head>
<meta charset="utf-8">
<meta name="viewport" content="width=device-width, initial-scale=1">
<title>$([System.Net.WebUtility]::HtmlEncode($title))</title>
<style>
body { font-family: Segoe UI, sans-serif; line-height: 1.45; max-width: 52rem; margin: 1.5rem auto; padding: 0 1rem; color: #1a1a1a; }
nav { font-size: 0.95rem; margin-bottom: 1.5rem; }
nav a { margin-right: 0.8rem; }
section { margin: 2rem 0; padding-top: 0.5rem; border-top: 1px solid #ddd; }
pre { background: #f4f4f4; padding: 0.8rem; overflow: auto; }
code { font-family: Consolas, monospace; }
table { border-collapse: collapse; margin: 1rem 0; }
th, td { border: 1px solid #ccc; padding: 0.3rem 0.6rem; vertical-align: top; }
img { max-width: 100%; }
</style>
</head>
<body>
<nav>$($nav.ToString())</nav>
$($sections.ToString())
</body>
</html>
"@

$directory = Split-Path $OutputFile -Parent
if ($directory) { New-Item -ItemType Directory -Force $directory | Out-Null }
[IO.File]::WriteAllText($OutputFile, $html)
