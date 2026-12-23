param([string]$Results, [int]$Width = 1600)
# Artifacts cannot be downloaded from everywhere; the log can. Each image goes out as base64, in lines of 4000 characters.
Add-Type -AssemblyName System.Drawing
foreach ($file in (Get-ChildItem $Results -Recurse -Filter '*.png' -ErrorAction SilentlyContinue | Sort-Object LastWriteTime)) {
    $image = [Drawing.Image]::FromFile($file.FullName)
    $scale = [Math]::Min(1, $Width / $image.Width)
    $bitmap = New-Object Drawing.Bitmap ([int]($image.Width * $scale)), ([int]($image.Height * $scale)), ([Drawing.Imaging.PixelFormat]::Format24bppRgb)
    $graphics = [Drawing.Graphics]::FromImage($bitmap)
    $graphics.InterpolationMode = [Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
    $graphics.DrawImage($image, 0, 0, $bitmap.Width, $bitmap.Height)
    $stream = New-Object IO.MemoryStream
    $bitmap.Save($stream, [Drawing.Imaging.ImageFormat]::Png)
    $text = [Convert]::ToBase64String($stream.ToArray())
    [Console]::Out.WriteLine("-----BEGIN IMAGE $($file.Name) $($text.Length)-----")
    for ($at = 0; $at -lt $text.Length; $at += 4000) { [Console]::Out.WriteLine($text.Substring($at, [Math]::Min(4000, $text.Length - $at))) }
    [Console]::Out.WriteLine("-----END IMAGE $($file.Name)-----")
    $graphics.Dispose(); $bitmap.Dispose(); $image.Dispose()
}
