Imports System.IO
Imports System.Text
Imports System.Text.Json

''' <summary>画面の設定(無料版・有料版で共通の保存場所)。</summary>
Public Class AppSettings
    Public Property SourceFolder As String = ""
    Public Property DestinationRoot As String = ""
    Public Property GroupByYearMonth As Boolean = False
    ''' <summary>0=連番付与、1=スキップ(CollisionPolicy)。</summary>
    Public Property Collision As Integer = 0
    Public Property MinAgeDays As Integer = 0
    ''' <summary>拡張子ごとの振り分けルール(ユーザーが編集・保存できる)。</summary>
    Public Property ExtensionRules As New List(Of ExtensionRule)()
End Class

Public Module SettingsStore

    Private ReadOnly JsonOptions As New JsonSerializerOptions With {
        .WriteIndented = True,
        .Encoder = Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping}

    Public Function DefaultSettingsPath() As String
        Return Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "DownloadOkataduke", "settings.json")
    End Function

    ''' <summary>読み込み。壊れている・無い場合は既定値を返す。</summary>
    Public Function Load(path As String) As AppSettings
        Try
            If Not String.IsNullOrWhiteSpace(path) AndAlso File.Exists(path) Then
                Dim settings = JsonSerializer.Deserialize(Of AppSettings)(
                    File.ReadAllText(path, Encoding.UTF8), JsonOptions)
                If settings IsNot Nothing Then
                    If settings.ExtensionRules Is Nothing Then
                        settings.ExtensionRules = New List(Of ExtensionRule)()
                    End If
                    Return settings
                End If
            End If
        Catch
            ' 壊れた設定は既定値で起動する(上書き保存で直る)
        End Try
        Return New AppSettings()
    End Function

    Public Sub Save(path As String, settings As AppSettings)
        If String.IsNullOrWhiteSpace(path) Then Return
        Dim dir = IO.Path.GetDirectoryName(path)
        If Not String.IsNullOrEmpty(dir) Then Directory.CreateDirectory(dir)
        File.WriteAllText(path, JsonSerializer.Serialize(settings, JsonOptions),
                          New UTF8Encoding(False))
    End Sub

    ''' <summary>ダウンロードフォルダの既定パス(ユーザープロファイル配下)。</summary>
    Public Function DefaultDownloadsFolder() As String
        Return Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            "Downloads")
    End Function

End Module
