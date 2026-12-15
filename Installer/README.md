# インストーラーについて(無料版)

`DownloadOkatadukeSetup.vdproj` はVisual Studio Setup Projectです。
製品名は「ダウンロードお片付け(無料版)」、ProductVersion 1.0.0 です。

## ビルド手順(Visual Studio上)
1. 先に本体をpublishする(単一ファイル、.NET 10デスクトップランタイム前提):
   `Installer\build.ps1` を実行する(publishして `publish\` に出力し、selftestも実行)。
   出力先: `publish\DownloadOkataduke.exe`
   (vdprojはこのpublish出力をApplication Folderへ配置する設定です)
2. Visual Studioで `DownloadOkatadukeSetup.vdproj` を開く(Setup Project拡張機能が必要)。
3. Releaseでビルドし、生成されたSetup.exe/msiを実機で確認する。

vdprojはコマンドラインの `dotnet build` ではビルドできません(Visual Studio上のみ)。
前提条件として .NET デスクトップランタイム 10.0 (x64) を設定しています。
