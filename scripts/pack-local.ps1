# Crée l'installateur sur ton PC pour le tester (sans passer par GitHub).
param([string]$Version = "0.1.0")
dotnet tool install -g vpk --version 1.2.161 2>$null
dotnet publish src/Island/Island.csproj -c Release -r win-x64 --self-contained false -p:Version=$Version -o publish
vpk pack --packId Island --packTitle Island --packVersion $Version --packDir publish --mainExe Island.exe --framework net8.0-x64-desktop --outputDir Releases
Write-Host "Installateur dans le dossier Releases (fichier *-Setup.exe)"
