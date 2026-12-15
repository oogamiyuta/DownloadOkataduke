Imports System.IO
Imports System.Text

''' <summary>クラッシュログの保存。</summary>
Public Module Diagnostics

    Public Function SaveCrashLog(ex As Exception) As String
        Try
            Dim dir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "DownloadOkataduke", "logs")
            Directory.CreateDirectory(dir)
            Dim logPath = Path.Combine(dir,
                $"crash-{DateTime.Now:yyyyMMdd-HHmmss}.log")
            File.WriteAllText(logPath,
                $"{DateTime.Now:yyyy-MM-dd HH:mm:ss}{vbLf}{ex}{vbLf}",
                New UTF8Encoding(False))
            Return logPath
        Catch
            Return ""
        End Try
    End Function

End Module
