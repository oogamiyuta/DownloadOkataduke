# ダウンロードお片付け (無料版) publish手順
# 実行後、Visual Studioで DownloadOkatadukeSetup.vdproj をビルドすると
# インストーラー(Setup.exe / msi)ができる。vdprojのビルドには
# Visual StudioとSetup Project拡張機能が必要。
$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot

Push-Location $root
try {
    dotnet publish DownloadOkataduke.vbproj -c Release -r win-x64 --self-contained false `
        -p:PublishSingleFile=true -o publish
    if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed" }

    # 自動検証も一緒に回す(全合格で終了コード0)
    # WinExeはそのまま実行すると待たずに進むため、Start-Process -Waitで待つ
    $proc = Start-Process -FilePath ".\publish\DownloadOkataduke.exe" `
        -ArgumentList "--selftest", "selftest-output" -Wait -PassThru
    if ($proc.ExitCode -ne 0) { throw "selftest failed" }

    Write-Host "publish完了: $root\publish"
    Write-Host "次に Visual Studio で Installer\DownloadOkatadukeSetup.vdproj をReleaseビルドしてください。"
}
finally {
    Pop-Location
}
