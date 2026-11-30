# Génère le logo du jeu (Assets/UI/Logo.png en noir, Assets/UI/Logo_Blanc.png en blanc).
# Deux chats qui se coursent (celui de derrière lève la patte pour une claque)
# et un troisième qui saute par-dessus un canapé.
# Lancer : powershell -ExecutionPolicy Bypass -File Outils\Logo.ps1

Add-Type -AssemblyName System.Drawing
$root = Split-Path -Parent (Split-Path -Parent $MyInvocation.MyCommand.Path)

function Draw-Logo([System.Drawing.Color]$inkColor, [System.Drawing.Color]$eyeColor, [string]$path) {
    $W = 1600; $H = 720
    $bmp = New-Object System.Drawing.Bitmap $W, $H, ([System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $g.TextRenderingHint = [System.Drawing.Text.TextRenderingHint]::AntiAliasGridFit
    $g.Clear([System.Drawing.Color]::Transparent)
    $g.TranslateTransform(0, -175)

    $ink = New-Object System.Drawing.SolidBrush $inkColor
    $eye = New-Object System.Drawing.SolidBrush $eyeColor

    function Pen([float]$w) {
        $p = New-Object System.Drawing.Pen $inkColor, $w
        $p.StartCap = [System.Drawing.Drawing2D.LineCap]::Round
        $p.EndCap = [System.Drawing.Drawing2D.LineCap]::Round
        return $p
    }

    function Leg([float]$x1, [float]$y1, [float]$x2, [float]$y2) {
        $p = Pen 15
        $g.DrawLine($p, $x1, $y1, $x2, $y2)
        $g.FillEllipse($ink, $x2 - 10, $y2 - 8, 20, 16)
    }

    # Chat vu de profil, tourné vers la droite. Pose : "fuite", "claque" ou "saut".
    function Draw-Cat([float]$x, [float]$y, [float]$scale, [float]$angle, [string]$pose) {
        $state = $g.Save()
        $g.TranslateTransform($x, $y)
        $g.RotateTransform($angle)
        $g.ScaleTransform($scale, $scale)

        # Queue
        $tail = Pen 14
        if ($pose -eq "saut") { $g.DrawBezier($tail, -62, -6, -110, -10, -140, -40, -150, -80) }
        else { $g.DrawBezier($tail, -62, -6, -112, -12, -124, -72, -92, -98) }

        # Pattes
        if ($pose -eq "saut") {
            Leg 48 6 128 0; Leg 36 12 118 22
            Leg -44 10 -122 26; Leg -34 14 -108 44
        } elseif ($pose -eq "claque") {
            Leg 52 -6 132 -56     # patte levée pour la claque
            Leg 36 16 98 54
            Leg -44 14 -112 34; Leg -34 18 -92 58
        } else {
            Leg 48 12 116 36; Leg 36 16 92 58
            Leg -44 14 -114 30; Leg -34 18 -96 56
        }

        # Corps, poitrail, tête, oreilles
        $g.FillEllipse($ink, -72, -30, 144, 58)
        $g.FillEllipse($ink, 18, -34, 62, 54)
        $g.FillEllipse($ink, 52, -70, 66, 60)
        $g.FillPolygon($ink, [System.Drawing.PointF[]]@(
            (New-Object System.Drawing.PointF 54, -50), (New-Object System.Drawing.PointF 62, -102), (New-Object System.Drawing.PointF 88, -62)))
        $g.FillPolygon($ink, [System.Drawing.PointF[]]@(
            (New-Object System.Drawing.PointF 84, -64), (New-Object System.Drawing.PointF 110, -104), (New-Object System.Drawing.PointF 118, -50)))
        # Œil
        $g.FillEllipse($eye, 94, -50, 11, 14)
        $g.Restore($state)
    }

    function Streak([float]$x, [float]$y, [float]$len, [float]$w) {
        $p = Pen $w
        $g.DrawLine($p, $x, $y, $x + $len, $y)
    }

    # Sol
    $ground = Pen 6
    $g.DrawLine($ground, 110, 650, 860, 650)
    $g.DrawLine($ground, 900, 650, 1490, 650)

    # Traits de vitesse derrière les coureurs
    Streak 90 520 120 9;  Streak 60 565 170 9;  Streak 110 610 90 9


    # Les deux chats qui se coursent
    Draw-Cat 330 570 1.15 -4 "claque"
    Draw-Cat 700 560 1.25 -7 "fuite"

    # Canapé
    $sofa = New-Object System.Drawing.Drawing2D.GraphicsPath ([System.Drawing.Drawing2D.FillMode]::Winding)
    function RoundRect([System.Drawing.Drawing2D.GraphicsPath]$p, [float]$x, [float]$y, [float]$w, [float]$h, [float]$r) {
        $p.AddArc($x, $y, $r, $r, 180, 90); $p.AddArc($x + $w - $r, $y, $r, $r, 270, 90)
        $p.AddArc($x + $w - $r, $y + $h - $r, $r, $r, 0, 90); $p.AddArc($x, $y + $h - $r, $r, $r, 90, 90); $p.CloseFigure()
    }
    RoundRect $sofa 1000 470 360 120 40     # dossier
    RoundRect $sofa 975 540 410 80 30       # assise
    RoundRect $sofa 955 505 70 115 34       # accoudoir gauche
    RoundRect $sofa 1335 505 70 115 34      # accoudoir droit
    $g.FillPath($ink, $sofa)
    $g.FillRectangle($ink, 990, 618, 18, 30)
    $g.FillRectangle($ink, 1352, 618, 18, 30)

    # Arc du saut et chat qui saute au-dessus du canapé
    $arc = New-Object System.Drawing.Pen $inkColor, 5
    $arc.DashStyle = [System.Drawing.Drawing2D.DashStyle]::Dash
    $arc.DashCap = [System.Drawing.Drawing2D.DashCap]::Round
    $g.DrawBezier($arc, 900, 600, 1000, 300, 1300, 270, 1450, 560)
    Draw-Cat 1180 335 1.1 -12 "saut"

    # Titre
    $fontName = "Segoe UI Black"
    if (-not ((New-Object System.Drawing.Text.InstalledFontCollection).Families | Where-Object { $_.Name -eq $fontName })) { $fontName = "Arial Black" }
    $font = New-Object System.Drawing.Font $fontName, 150, ([System.Drawing.FontStyle]::Bold), ([System.Drawing.GraphicsUnit]::Pixel)
    $fmt = New-Object System.Drawing.StringFormat
    $fmt.Alignment = [System.Drawing.StringAlignment]::Center
    $g.DrawString("JEU DU CHAT", $font, $ink, (New-Object System.Drawing.RectangleF 0, 690, $W, 200), $fmt)

    $g.Dispose()
    $bmp.Save($path, [System.Drawing.Imaging.ImageFormat]::Png)
    $bmp.Dispose()
}

$ui = Join-Path $root "Assets\UI"
Draw-Logo ([System.Drawing.Color]::FromArgb(255, 14, 14, 14)) ([System.Drawing.Color]::FromArgb(255, 255, 255, 255)) (Join-Path $ui "Logo.png")
Draw-Logo ([System.Drawing.Color]::FromArgb(255, 255, 255, 255)) ([System.Drawing.Color]::FromArgb(255, 14, 14, 14)) (Join-Path $ui "Logo_Blanc.png")
Write-Output "Logo OK : $ui"
