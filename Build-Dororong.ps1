$ErrorActionPreference = 'Stop'
Push-Location $PSScriptRoot
try {
    $gifs = @(Get-ChildItem -LiteralPath .\TypingPets -Filter '*.gif' -File | Sort-Object Name)
    if ($gifs.Count -ne 20) { throw 'Expected 20 GIF files' }
    $resources = for ($i=0; $i -lt 20; $i++) {
        if (-not $gifs[$i].Name.StartsWith(('{0:D2}_' -f ($i+1)))) {throw 'Unexpected GIF order'}
        "/resource:$($gifs[$i].FullName),pet$i"
    }
    & "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /codepage:65001 /target:winexe /optimize+ /out:DororongSmooth.exe @resources DororongAll.cs Motion.cs BarcodeForm.cs PetTools.cs
    if ($LASTEXITCODE -ne 0) {throw 'Compile failed'}
} finally { Pop-Location }

