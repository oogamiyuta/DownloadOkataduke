Imports System.IO

''' <summary>
''' 使用中・書き込み途中ファイルの判定(無料版・有料版共通)。
''' ダウンロード中や他アプリが開いているファイルは移動せず、
''' 終わってから再試行できるようにする。
''' </summary>
Public Module FileSafety

    ''' <summary>
    ''' ファイルが使用中(他プロセスが開いている/書き込み中)か。
    ''' 排他で開けなければ使用中とみなす。存在しない場合は False
    ''' (見つからない扱いは呼び出し側で行う)。
    ''' </summary>
    Public Function IsInUse(path As String) As Boolean
        If String.IsNullOrWhiteSpace(path) OrElse Not File.Exists(path) Then
            Return False
        End If
        Try
            Using stream = File.Open(path, FileMode.Open, FileAccess.Read,
                                     FileShare.None)
            End Using
            Return False
        Catch ex As IOException
            Return True
        Catch ex As UnauthorizedAccessException
            Return True
        End Try
    End Function

    ''' <summary>
    ''' 書き込みが落ち着いたか(サイズと更新時刻が待ち時間の前後で同じで、
    ''' 使用中でもない)。フォルダ監視の自動整理で使う。
    ''' </summary>
    Public Function IsWriteSettled(path As String, waitMilliseconds As Integer) As Boolean
        If String.IsNullOrWhiteSpace(path) OrElse Not File.Exists(path) Then
            Return False
        End If
        If Classifier.IsIncomplete(path) Then Return False
        Dim before As New FileInfo(path)
        Dim sizeBefore = before.Length
        Dim timeBefore = before.LastWriteTimeUtc
        If waitMilliseconds > 0 Then Threading.Thread.Sleep(waitMilliseconds)
        If Not File.Exists(path) Then Return False
        Dim after As New FileInfo(path)
        If after.Length <> sizeBefore OrElse after.LastWriteTimeUtc <> timeBefore Then
            Return False
        End If
        Return Not IsInUse(path)
    End Function

End Module
