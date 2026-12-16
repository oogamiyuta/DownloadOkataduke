Imports System.IO

''' <summary>
''' 標準分類。拡張子から分類フォルダ名を決める。
''' 判定できないものは「その他」。ダウンロード途中の拡張子は
''' 分類せず、移動対象から外す(Planner側でスキップ)。
''' </summary>
Public Module Classifier

    Public Const CategoryImage As String = "画像"
    Public Const CategoryVideo As String = "動画"
    Public Const CategoryAudio As String = "音声"
    Public Const CategoryDocument As String = "文書"
    Public Const CategoryArchive As String = "圧縮"
    Public Const CategoryInstaller As String = "インストーラー"
    Public Const CategoryOther As String = "その他"

    Private ReadOnly ImageExts As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase) From {
        ".png", ".jpg", ".jpeg", ".gif", ".bmp", ".webp", ".svg", ".ico",
        ".tif", ".tiff", ".heic", ".heif", ".avif", ".psd", ".ai"}
    Private ReadOnly VideoExts As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase) From {
        ".mp4", ".mkv", ".avi", ".mov", ".wmv", ".flv", ".webm", ".m4v",
        ".mpg", ".mpeg", ".ts", ".m2ts"}
    Private ReadOnly AudioExts As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase) From {
        ".mp3", ".wav", ".flac", ".m4a", ".aac", ".ogg", ".wma", ".opus", ".mid", ".midi"}
    Private ReadOnly DocumentExts As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase) From {
        ".pdf", ".doc", ".docx", ".xls", ".xlsx", ".ppt", ".pptx", ".txt",
        ".md", ".csv", ".rtf", ".odt", ".ods", ".odp", ".epub", ".html", ".htm"}
    Private ReadOnly ArchiveExts As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase) From {
        ".zip", ".7z", ".rar", ".tar", ".gz", ".bz2", ".xz", ".tgz", ".cab", ".iso"}
    Private ReadOnly InstallerExts As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase) From {
        ".exe", ".msi", ".msix", ".appx", ".dmg", ".pkg", ".deb", ".rpm", ".apk"}
    Private ReadOnly IncompleteExts As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase) From {
        ".crdownload", ".part", ".download", ".tmp", ".partial"}

    ''' <summary>標準分類の一覧(表示順)。</summary>
    Public ReadOnly Property AllCategories As IReadOnlyList(Of String)
        Get
            Return New List(Of String) From {
                CategoryImage, CategoryVideo, CategoryAudio, CategoryDocument,
                CategoryArchive, CategoryInstaller, CategoryOther}
        End Get
    End Property

    ''' <summary>ファイル名から分類フォルダ名を返す。</summary>
    Public Function Classify(fileName As String) As String
        If String.IsNullOrWhiteSpace(fileName) Then Return CategoryOther
        Dim ext = Path.GetExtension(fileName.Trim())
        If String.IsNullOrEmpty(ext) Then Return CategoryOther
        If ImageExts.Contains(ext) Then Return CategoryImage
        If VideoExts.Contains(ext) Then Return CategoryVideo
        If AudioExts.Contains(ext) Then Return CategoryAudio
        If DocumentExts.Contains(ext) Then Return CategoryDocument
        If ArchiveExts.Contains(ext) Then Return CategoryArchive
        If InstallerExts.Contains(ext) Then Return CategoryInstaller
        Return CategoryOther
    End Function

    ''' <summary>
    ''' 拡張子ルールを優先して分類する。ルールに一致しなければ標準分類。
    ''' </summary>
    Public Function Classify(fileName As String,
                             rules As IEnumerable(Of ExtensionRule)) As String
        Dim fromRule = ExtensionRuleEngine.ResolveSubfolder(fileName, rules)
        If Not String.IsNullOrWhiteSpace(fromRule) Then Return fromRule
        Return Classify(fileName)
    End Function

    ''' <summary>ダウンロード途中とみなす拡張子か。</summary>
    Public Function IsIncomplete(fileName As String) As Boolean
        If String.IsNullOrWhiteSpace(fileName) Then Return False
        Dim ext = Path.GetExtension(fileName.Trim())
        Return Not String.IsNullOrEmpty(ext) AndAlso IncompleteExts.Contains(ext)
    End Function

End Module
