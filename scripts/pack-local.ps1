# Crée l'installateur sur ton PC pour le tester (sans passer par GitHub).
# Signature facultative : .\scripts\pack-local.ps1 -CertPath C:\chemin\certificat.pfx -CertPassword "motdepasse"
param([string]$Version = "0.3.0", [string]$CertPath = "", [string]$CertPassword = "")
dotnet tool install -g vpk --version 1.2.161 2>$null
dotnet publish src/Island/Island.csproj -c Release -r win-x64 --self-contained false -p:Version=$Version -o publish
$packArgs = @('pack', '--packId', 'Island', '--packTitle', 'Island', '--packVersion', $Version, '--packDir', 'publish',
              '--mainExe', 'Island.exe', '--framework', 'net8.0-x64-desktop', '--runtime', 'win-x64',
              '--icon', 'src/Island/Assets/Island.ico', '--outputDir', 'Releases')
if ($CertPath) { $packArgs += @('--signParams', "/f `"$CertPath`" /p `"$CertPassword`" /fd sha256 /tr http://timestamp.digicert.com /td sha256") }
vpk @packArgs
Write-Host "Installateur dans le dossier Releases (fichier *-Setup.exe)"
