Imports System.IO

''' <summary>
''' 拡張子ごとの振り分けルール(無料版・有料版共通)。
''' 例: .png -> 画像、.psd -> デザイン素材。
''' ユーザーが画面で編集し、設定に保存できる。
''' </summary>
Public Class ExtensionRule
    ''' <summary>拡張子(例: .png)。ドットなしで保存されても判定時に補う。</summary>
    Public Property Extension As String = ""
    ''' <summary>分類先フォルダの下に作るサブフォルダ名(例: 画像、仕事\請求書)。</summary>
    Public Property DestinationSubfolder As String = ""
    ''' <summary>無効なルールは判定に使わない(削除せず一時的に止められる)。</summary>
    Public Property Enabled As Boolean = True

    Public Function Clone() As ExtensionRule
        Return New ExtensionRule With {
            .Extension = Extension,
            .DestinationSubfolder = DestinationSubfolder,
            .Enabled = Enabled}
    End Function

    Public Function Describe() As String
        Dim state = If(Enabled, "", "(無効) ")
        Return $"{state}{ExtensionRuleEngine.NormalizeExtension(Extension)} -> {DestinationSubfolder}"
    End Function
End Class

Public Module ExtensionRuleEngine

    ''' <summary>拡張子を「.png」形式にそろえる(小文字)。空なら空文字。</summary>
    Public Function NormalizeExtension(ext As String) As String
        If String.IsNullOrWhiteSpace(ext) Then Return ""
        Dim e = ext.Trim().ToLowerInvariant()
        If e.StartsWith("*.") Then e = e.Substring(1)
        If Not e.StartsWith(".") Then e = "." & e
        Return e
    End Function

    ''' <summary>
    ''' 移動先サブフォルダとして安全か。
    ''' 絶対パス・ドライブ指定・「..」による分類先の外への逸脱・
    ''' Windowsで使えない文字を拒否する。
    ''' </summary>
    Public Function IsSafeSubfolder(subfolder As String) As Boolean
        If String.IsNullOrWhiteSpace(subfolder) Then Return False
        Dim s = subfolder.Trim()
        If Path.IsPathRooted(s) Then Return False
        If s.Length >= 2 AndAlso s(1) = ":"c Then Return False
        Dim invalid = Path.GetInvalidFileNameChars()
        For Each segment In s.Split("\"c, "/"c)
            Dim part = segment.Trim()
            If part.Length = 0 Then Return False
            If part = "." OrElse part = ".." Then Return False
            If part.IndexOfAny(invalid) >= 0 Then Return False
            If part.EndsWith(".") OrElse part.EndsWith(" ") Then Return False
        Next
        Return True
    End Function

    ''' <summary>ルール一覧の検証。問題があれば理由の一覧を返す(空=正常)。</summary>
    Public Function Validate(rules As IEnumerable(Of ExtensionRule)) As List(Of String)
        Dim errors As New List(Of String)()
        If rules Is Nothing Then Return errors
        Dim seen As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
        For Each rule In rules
            If rule Is Nothing Then
                errors.Add("空のルールがあります。")
                Continue For
            End If
            Dim ext = NormalizeExtension(rule.Extension)
            If ext.Length < 2 OrElse ext.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 OrElse
               ext.Contains("*") OrElse ext.Contains("?") Then
                errors.Add($"拡張子が不正です: {rule.Extension}")
            ElseIf rule.Enabled AndAlso Not seen.Add(ext) Then
                errors.Add($"拡張子 {ext} のルールが重複しています。")
            End If
            If Not IsSafeSubfolder(rule.DestinationSubfolder) Then
                errors.Add($"移動先サブフォルダが不正です: {rule.DestinationSubfolder}" &
                           "(絶対パスや「..」は使えません)")
            End If
        Next
        Return errors
    End Function

    ''' <summary>
    ''' ファイル名に一致する有効なルールの移動先サブフォルダ。
    ''' 一致しなければ Nothing(標準分類を使う)。
    ''' </summary>
    Public Function ResolveSubfolder(fileName As String,
                                     rules As IEnumerable(Of ExtensionRule)) As String
        If String.IsNullOrWhiteSpace(fileName) OrElse rules Is Nothing Then Return Nothing
        Dim ext = Path.GetExtension(fileName.Trim())
        If String.IsNullOrEmpty(ext) Then Return Nothing
        For Each rule In rules
            If rule Is Nothing OrElse Not rule.Enabled Then Continue For
            If Not IsSafeSubfolder(rule.DestinationSubfolder) Then Continue For
            If String.Equals(NormalizeExtension(rule.Extension), ext,
                             StringComparison.OrdinalIgnoreCase) Then
                Return rule.DestinationSubfolder.Trim()
            End If
        Next
        Return Nothing
    End Function

    ''' <summary>標準分類を元にした初期ルール(編集画面の初期値・リセット用)。</summary>
    Public Function DefaultRules() As List(Of ExtensionRule)
        Dim pairs As (String, String)() = {
            (".png", Classifier.CategoryImage), (".jpg", Classifier.CategoryImage),
            (".jpeg", Classifier.CategoryImage), (".gif", Classifier.CategoryImage),
            (".webp", Classifier.CategoryImage),
            (".mp4", Classifier.CategoryVideo), (".mkv", Classifier.CategoryVideo),
            (".mov", Classifier.CategoryVideo),
            (".mp3", Classifier.CategoryAudio), (".wav", Classifier.CategoryAudio),
            (".flac", Classifier.CategoryAudio),
            (".pdf", Classifier.CategoryDocument), (".docx", Classifier.CategoryDocument),
            (".xlsx", Classifier.CategoryDocument), (".txt", Classifier.CategoryDocument),
            (".zip", Classifier.CategoryArchive), (".7z", Classifier.CategoryArchive),
            (".rar", Classifier.CategoryArchive),
            (".exe", Classifier.CategoryInstaller), (".msi", Classifier.CategoryInstaller)}
        Return pairs.Select(Function(p) New ExtensionRule With {
            .Extension = p.Item1, .DestinationSubfolder = p.Item2}).ToList()
    End Function

    Public Function CloneRules(rules As IEnumerable(Of ExtensionRule)) As List(Of ExtensionRule)
        If rules Is Nothing Then Return New List(Of ExtensionRule)()
        Return rules.Where(Function(r) r IsNot Nothing).
                     Select(Function(r) r.Clone()).ToList()
    End Function

End Module
