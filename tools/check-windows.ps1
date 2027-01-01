param([Parameter(Mandatory)][string]$Folder)
$ErrorActionPreference = 'Stop'
$app = Start-Process -FilePath "$PWD/$Folder/MdlVisZF.Desktop.exe" -ArgumentList GeometryDemo.mdx -WorkingDirectory "$PWD/$Folder" -PassThru
try {
  for ($i = 0; $i -lt 60; $i++) {
    Start-Sleep -Milliseconds 500
    $app.Refresh()
    if ($app.HasExited) { throw "Startup failed with exit code $($app.ExitCode)" }
    if ($app.MainWindowTitle -like 'MdlVisZF*GeometryDemo.mdx' -and $app.Responding) {
      Write-Host $app.MainWindowTitle
      break
    }
  }
  if ($i -eq 60) { throw "Expected a responsive editor with GeometryDemo.mdx within 30 seconds. Last title was $($app.MainWindowTitle)" }
} finally {
  if (!$app.HasExited) { $app.Kill() }
}
