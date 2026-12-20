$ErrorActionPreference = 'Stop'
$data = $env:NOTNOW_LINK_OPTIONS | ConvertFrom-Json
$shell = New-Object -ComObject WScript.Shell

function Update-NotNowLink($folder, $argument, $enabled) {
    if ([string]::IsNullOrWhiteSpace($folder)) { throw 'Windows folder is unavailable.' }
    $linkPath = [IO.Path]::Combine($folder, 'NotNow.lnk')
    $item = Get-Item -LiteralPath $linkPath -Force -ErrorAction SilentlyContinue
    $owned = $false
    if ($item -and !$item.PSIsContainer -and !($item.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
        $link = $shell.CreateShortcut($linkPath)
        if ($link.TargetPath -and $link.WorkingDirectory) {
            $owned = $link.Description -eq 'NotNow managed shortcut' -and $link.Arguments -eq $argument -and
                [IO.Path]::GetDirectoryName($link.TargetPath) -eq $data.home -and
                [IO.Path]::GetFileName($link.TargetPath) -match '^NotNow-[a-f0-9]{12}\.exe$' -and
                $link.WorkingDirectory -eq $data.home
        }
    }
    if ($item -and !$owned) { return @{present=$false; conflict=$true} }
    if ($enabled -eq $false -and $owned) {
        [IO.File]::Delete($linkPath)
        $owned = $false
    } elseif ($enabled -eq $true -and !$owned) {
        [IO.Directory]::CreateDirectory($folder) | Out-Null
        $tmp = [IO.Path]::Combine($folder, 'NotNow-' + [Guid]::NewGuid().ToString('N') + '.lnk')
        try {
            $link = $shell.CreateShortcut($tmp)
            $link.TargetPath = $data.executable
            $link.Arguments = $argument
            $link.WorkingDirectory = $data.home
            $link.IconLocation = $data.executable + ',0'
            $link.Description = 'NotNow managed shortcut'
            $link.Save()
            [IO.File]::Move($tmp, $linkPath)
            $owned = $true
        } finally {
            if ([IO.File]::Exists($tmp)) { [IO.File]::Delete($tmp) }
        }
    }
    return @{present=$owned; conflict=$false}
}

if ($data.testProfile) {
    $desktop = [IO.Path]::Combine($data.testProfile, 'Desktop')
    $startup = [IO.Path]::Combine($data.testProfile, 'Startup')
} else {
    $desktop = [Environment]::GetFolderPath([Environment+SpecialFolder]::DesktopDirectory)
    $startup = [Environment]::GetFolderPath([Environment+SpecialFolder]::Startup)
}
@{
    startup=(Update-NotNowLink $startup 'shortcut-tray' $data.startup)
    desktop=(Update-NotNowLink $desktop 'shortcut-gui' $data.desktop)
} | ConvertTo-Json -Compress
