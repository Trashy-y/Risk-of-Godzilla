# Run with PowerShell on Windows. Draws Shin Godzilla's skill icons as Unity's bottom-up RGBA textures.
using namespace System.Windows
using namespace System.Windows.Media
using namespace System.Windows.Media.Imaging
$ErrorActionPreference='Stop'
Add-Type -AssemblyName PresentationCore,PresentationFramework
function Paint-Path($fill,$path,$edge=$null,$width=1){
    $pen=if($edge){[Pen]::new([Brush]$edge,$width)}
    if($pen){$pen.LineJoin='Round'}
    $dc.DrawGeometry([Brush]$fill,$pen,[Geometry]::Parse($path))
}
function Paint-Line($color,$path,$width){
    $pen=[Pen]::new([Brush]$color,$width); $pen.StartLineCap=$pen.EndLineCap='Round'
    $dc.DrawGeometry($null,$pen,[Geometry]::Parse($path))
}
function Paint-Disc($fill,$x,$y,$rx,$ry=$rx){ $dc.DrawEllipse([Brush]$fill,$null,[Point]::new($x,$y),$rx,$ry) }
function Paint-Flare($x,$y,$r,$color){
    $brush=[RadialGradientBrush]::new([Color]$color,[Color]('#00'+$color.Substring(3)))
    $dc.DrawEllipse($brush,$null,[Point]::new($x,$y),$r,$r)
}
function Paint-Drop($x,$y,$s,$angle=0){
    $dc.PushTransform([TranslateTransform]::new($x,$y)); $dc.PushTransform([RotateTransform]::new($angle)); $dc.PushTransform([ScaleTransform]::new($s,$s))
    Paint-Path $mid 'M0 -12Q8 1 6 7Q0 14 -6 7Q-8 1 0 -12Z' $ink 2
    Paint-Path $pale 'M-1 -4Q-5 4 -2 7Q0 4 -1 -4Z'
    $dc.Pop(); $dc.Pop(); $dc.Pop()
}
$gold='#FFD674'; $fire='#FF7039'
foreach($key in 'Passive','BITE','GILL','SLIDE','THROES','MAUL','WHIP','COLLAPSE','MELT','LASH','BARRAGE','MARCH','BREATH','DorsalTargeting','HardenedCarapace','AcceleratedRegeneration','ThermalDischarge','AtomicInterception','FocusedFission'){
    if($key -in 'LASH','BARRAGE','MARCH','BREATH','Passive','DorsalTargeting','AtomicInterception','FocusedFission'){ $ink='#12071F'; $mid='#7B2FE6'; $light='#C390FF'; $pale='#FAF2FF'; $glow='#CF4E1A9A'; $edge='#7F62B4' }
    else { $ink='#1C060A'; $mid='#C21A2C'; $light='#FF6F5E'; $pale='#FFF2EA'; $glow='#CF8A1622'; $edge='#B05A62' }
    $v=[DrawingVisual]::new()
    $dc=$v.RenderOpen()
    $dc.PushTransform([ScaleTransform]::new(5.12,5.12))
    Paint-Path $ink 'M0 0H100V100H0Z'
    Paint-Flare 52 50 61 $glow
    Paint-Path ('#30'+$mid.Substring(1)) 'M0 64L64 0H73L0 81Z M24 100L100 13V22Z M56 100L100 53V55Z M0 44L49 0H51Z'
    switch ($key){
    Passive {
        foreach($angle in 0,120,240){
            $dc.PushTransform([RotateTransform]::new($angle,50,50))
            Paint-Path $light 'M16 34Q28 8 58 9L56 1L78 14L60 27L59 19Q36 18 25 39Z' $ink 2
            $dc.Pop()
        }
        Paint-Disc $ink 50 50 26 19
        Paint-Disc $pale 50 50 23 16
        Paint-Disc $mid 50 50 10
        Paint-Disc $ink 50 50 4.5
        Paint-Disc $pale 53 47 2
    }
    BITE {
        Paint-Path $mid 'M4 46Q10 6 50 6Q90 6 96 46L84 42Q50 26 16 42Z' $ink 2
        Paint-Path $mid 'M10 62Q20 94 50 94Q80 94 90 62L80 64Q50 80 20 64Z' $ink 2
        Paint-Path $pale 'M10 42L17 58L25 38L33 57L41 34L50 58L59 34L67 57L75 38L83 58L90 42Q50 20 10 42Z' $ink 2
        Paint-Path $pale 'M18 66L25 54L32 70L41 56L50 74L59 56L68 70L75 54L82 66Q50 88 18 66Z' $ink 2
        Paint-Drop 34 84 0.6; Paint-Drop 71 80 0.75
    }
    GILL {
        foreach($i in 0..2){
            $dc.PushTransform([TranslateTransform]::new(23*$i,4*$i))
            Paint-Path $light 'M8 8Q34 28 16 66Q14 36 8 8Z' $ink 2.5
            Paint-Path $ink 'M13 18Q26 32 17 54Q17 36 13 18Z'
            $dc.Pop()
        }
        Paint-Drop 24 80 0.9; Paint-Drop 47 86 1.0; Paint-Drop 72 88 0.8; Paint-Drop 86 52 0.8 -50; Paint-Drop 88 74 0.7 -35
    }
    SLIDE {
        Paint-Path $light 'M3 30L48 26L10 35Z M1 43L34 41L6 48Z M10 18L60 12L22 22Z'
        Paint-Path $pale 'M4 66Q22 50 44 48L48 38L55 46L61 36L67 47Q84 48 97 62L86 66L95 71Q66 82 38 77Q16 74 4 66Z' $ink 3
        Paint-Path $mid 'M14 67Q50 66 84 68Q62 79 38 75Q22 73 14 67Z'
        Paint-Disc $ink 82 58 2.6
        Paint-Path $mid 'M2 86Q30 78 60 84Q82 80 98 88Q60 97 2 86Z'
        Paint-Drop 30 90 0.45; Paint-Drop 88 88 0.5
    }
    THROES {
        Paint-Path $mid 'M50 0L58 22L80 6L74 30L99 28L80 46L100 62L76 64L84 90L60 74L50 100L40 74L16 90L24 64L0 62L20 46L1 28L26 30L20 6L42 22Z' $ink 2
        Paint-Path $light 'M50 14L56 30L70 20L66 36L84 37L70 48L84 58L66 60L70 76L56 68L50 84L44 68L30 76L34 60L16 58L30 48L16 37L34 36L30 20L44 30Z'
        Paint-Path $pale 'M26 52Q26 28 52 28Q74 30 73 50Q71 68 52 68Q38 66 39 52Q42 41 54 44Q60 48 55 55Q64 50 60 42Q52 34 42 41Q32 48 35 60Q28 60 26 52Z' $ink 2
    }
    MAUL {
        foreach($side in 1,-1){
            $dc.PushTransform([ScaleTransform]::new($side,1,50,50))
            foreach($i in 0..1){
                $dc.PushTransform([TranslateTransform]::new(17*$i,6*$i))
                Paint-Path $mid 'M6 92Q14 34 72 4L50 34L55 32Q28 58 6 92Z' $ink 2
                Paint-Path $pale 'M10 82Q22 40 66 10Q30 46 10 82Z'
                $dc.Pop()
            }
            $dc.Pop()
        }
        Paint-Flare 50 48 18 '#FFFFE2D0'
    }
    WHIP {
        Paint-Path $fire 'M78 98L66 88L50 92L62 80L56 66L72 74L84 60L86 76L100 78L88 87L94 99Z'
        Paint-Path $light 'M4 92Q0 14 50 8Q96 8 86 78Q78 40 52 33Q30 32 30 92Z' $ink 3
        Paint-Path $mid 'M14 92Q12 28 50 20Q80 20 84 62Q74 36 52 32Q29 30 29 92Z'
        Paint-Path $pale 'M8 60Q12 18 50 11Q22 24 8 60Z M80 84L78 74L86 80L94 74L90 84L96 90L87 88L82 95Z'
    }
    COLLAPSE {
        Paint-Path $light 'M20 4L26 30L30 8Z M72 6L74 34L82 10Z M47 2L50 22L54 3Z'
        Paint-Path $pale 'M50 74L16 42L33 42L33 24L67 24L67 42L84 42Z' $ink 3
        Paint-Path $mid 'M50 67L27 45L38 45L38 29L50 29Z'
        Paint-Path $fire 'M2 84L26 76L50 82L74 76L98 84L72 86L60 98L50 87L38 98L28 86Z' $ink 2
        Paint-Path $gold 'M16 83L34 80L50 84L66 80L84 83L58 86L50 92L42 86Z'
    }
    MELT {
        Paint-Flare 50 56 44 '#FFE0381E'
        foreach($x in 0,27,54){ $dc.PushTransform([TranslateTransform]::new($x,0)); Paint-Line $pale 'M22 34Q12 25 21 17Q30 9 21 2' 5; $dc.Pop() }
        Paint-Path $fire 'M10 70Q8 48 26 38Q26 50 34 52Q34 34 50 26Q52 42 64 48Q70 44 70 34Q92 50 90 72Q84 98 50 98Q14 98 10 70Z' $ink 2.5
        Paint-Path $gold 'M24 74Q24 60 36 58Q42 62 46 50Q56 58 62 62Q70 60 72 56Q80 74 70 86Q50 98 32 88Q24 82 24 74Z'
        Paint-Path $pale 'M38 80Q38 70 50 66Q62 72 62 80Q58 90 50 90Q40 90 38 80Z'
    }
    LASH {
        Paint-Path $light 'M20 90Q66 98 92 62Q72 104 20 90Z M4 30Q26 2 62 6Q28 8 4 30Z'
        Paint-Path $light 'M96 34L82 20L70 18L74 10L60 14Q20 14 8 48Q2 78 44 82Q70 82 78 66Q54 74 40 64Q28 50 48 38Q62 32 78 38L74 48L86 42Z' $ink 3
        Paint-Path $mid 'M66 22Q26 22 17 50Q12 74 46 76Q24 68 26 50Q32 28 66 22Z'
        Paint-Path $pale 'M95 34L82 22L72 20L66 24L78 26L70 30L82 33L76 38L84 40Z'
    }
    BARRAGE {
        foreach($end in '8 4','30 1','54 1','78 3','97 18'){ Paint-Line $mid "M44 72L$end" 7; Paint-Line $light "M44 72L$end" 4; Paint-Line $pale "M44 72L$end" 1.6 }
        Paint-Flare 44 70 26 '#FFE4C8FF'
        Paint-Path $light 'M2 96Q24 72 58 76L98 96Z' $ink 2.5
        Paint-Path $mid 'M8 84L10 60L22 74L28 48L38 68L48 44L54 68L68 54L68 76L84 70L82 88Q44 72 8 92Z' $ink 2.5
        Paint-Path $pale 'M13 76L12 66L18 74Z M29 68L29 55L35 68Z M46 66L48 52L51 67Z M63 73L66 62L65 74Z'
    }
    MARCH {
        Paint-Line $mid 'M8 78Q50 104 92 78' 5
        Paint-Line $light 'M18 90Q50 106 82 90' 3
        Paint-Path $light 'M34 4H66L64 38L88 60L94 78L78 70L72 82L60 70L50 86L40 70L28 82L22 70L6 78L12 60L36 38Z' $ink 3
        Paint-Path $mid 'M40 5H60L56 40L72 60L60 58L50 70L40 58L28 60L44 40Z'
        Paint-Path $pale 'M94 78L82 62L78 70Z M72 82L70 66L62 70Z M50 86L55 72L45 72Z M28 82L30 66L38 70Z M6 78L18 62L22 70Z'
    }
    BREATH {
        Paint-Flare 28 30 44 '#FF7A2BFF'
        Paint-Path $mid 'M22 18L100 62V100H72Z'
        Paint-Path $light 'M24 21L100 72V96L84 100Z'
        Paint-Path $pale 'M26 25L100 80V88Z'
        Paint-Path $fire 'M40 22L72 32L58 34L84 46L46 34Z M26 46L38 74L42 62L56 90L38 48Z'
        Paint-Path $light 'M2 8Q22 -2 48 12L38 16L36 24L30 18L26 26L20 20Q10 22 2 34Z' $ink 2.5
        Paint-Path $light 'M8 2Q-2 26 12 54L16 44L24 42L18 36L26 32L20 26Q22 12 34 4Z' $ink 2.5
        Paint-Path $pale 'M20 14L30 24L36 38L24 32L12 22Z'
    }
    DorsalTargeting {
        Paint-Line $light 'M50 58L82 16' 6; Paint-Line $pale 'M50 58L82 16' 2.4
        Paint-Path $light 'M2 98Q28 74 50 74Q74 74 98 98Z' $ink 2.5
        Paint-Path $mid 'M8 88L12 58L24 74L32 46L42 66L50 34L58 66L68 46L76 74L88 58L92 88Q50 66 8 88Z' $ink 2.5
        Paint-Path $pale 'M46 68L50 44L54 68Z M31 72L33 56L38 71Z M62 71L67 56L69 72Z'
        Paint-Line $pale 'M82 4V12 M82 22V30 M69 17H76 M88 17H96' 3.5
        Paint-Flare 82 17 13 '#FFFFFFFF'
    }
    HardenedCarapace {
        foreach($row in 2,1,0){ foreach($col in 0..3){
            $dc.PushTransform([TranslateTransform]::new($col*26-6+13*($row%2),$row*25+4))
            Paint-Path '#5A3A3E' 'M0 6Q13 -6 26 6Q29 30 13 40Q-3 30 0 6Z' $ink 3
            Paint-Path '#9A6A66' 'M4 8Q13 0 22 8Q20 20 13 34Q6 20 4 8Z'
            Paint-Path $pale 'M9 8Q13 4 17 8L13 24Z'
            $dc.Pop()
        } }
    }
    AcceleratedRegeneration {
        Paint-Flare 50 50 48 '#FFB01020'
        Paint-Path $mid 'M50 92Q6 60 8 34Q12 8 34 10Q46 12 50 26Q54 12 66 10Q88 8 92 34Q94 60 50 92Z' $ink 3
        Paint-Line $light 'M2 52H28L36 34L46 72L56 22L64 60L70 50H98' 9
        Paint-Line $pale 'M2 52H28L36 34L46 72L56 22L64 60L70 50H98' 4
    }
    ThermalDischarge {
        Paint-Flare 50 50 50 '#FFFF5A1E'
        foreach($angle in 0,45,90,135,180,225,270,315){ $dc.PushTransform([RotateTransform]::new($angle,50,50)); Paint-Path $fire 'M42 30L50 2L58 30L50 24Z' $ink 2; $dc.Pop() }
        Paint-Disc $ink 50 50 24
        Paint-Line $fire 'M50 50L38 34 M50 50L68 38 M50 50L64 66 M50 50L36 62 M50 50L30 48 M50 50L52 30 M50 50L49 70' 6
        Paint-Line $gold 'M50 50L38 34 M50 50L68 38 M50 50L64 66 M50 50L36 62 M50 50L30 48 M50 50L52 30 M50 50L49 70' 2.5
        Paint-Disc $pale 50 50 6
    }
    AtomicInterception {
        Paint-Line $mid 'M8 78Q6 22 50 16Q94 22 92 78' 10
        Paint-Line $light 'M8 78Q6 22 50 16Q94 22 92 78' 5
        Paint-Line $pale 'M8 78Q6 22 50 16Q94 22 92 78' 1.8
        Paint-Path $light 'M50 96L22 66L36 68L40 46L50 58L60 46L64 68L78 66Z' $ink 2.5
        Paint-Path $fire 'M94 2L74 34L66 22L58 38L62 14L74 16Z' $ink 2
        Paint-Flare 64 25 20 '#FFFFFFFF'
        Paint-Line $pale 'M50 58L56 44L52 38L63 26' 3
    }
    FocusedFission {
        Paint-Flare 50 54 50 '#FF8A2BFF'
        Paint-Path $mid 'M6 6Q50 -6 94 6L86 44L70 30L60 44L50 32L40 44L30 30L14 44Z' $ink 2.5
        Paint-Path $mid 'M12 94Q50 106 88 94L80 62L68 74L58 64L50 74L42 64L32 74L20 62Z' $ink 2.5
        Paint-Disc $light 50 53 19
        Paint-Disc $pale 50 53 12
        Paint-Line $pale 'M2 53H98' 3
        Paint-Line $light 'M50 53L18 48 M50 53L82 58' 3
    }
    }
    Paint-Path $null 'M1 1H99V99H1Z' $edge 2
    $dc.Pop()
    $dc.Close()
    $render=[RenderTargetBitmap]::new(512,512,96,96,[PixelFormats]::Pbgra32)
    $render.Render($v)
    $small=[TransformedBitmap]::new($render,[ScaleTransform]::new(0.25,0.25))
    $pixels=[byte[]]::new(65536)
    $small.CopyPixels($pixels,512,0)
    $data=[byte[]]::new(65544)
    $data[0]=$data[4]=128
    for($y=0;$y -lt 128;$y++){
        $j=8+(127-$y)*512
        for($i=$y*512;$i -lt ($y+1)*512;$i+=4){
            $data[$j]=$pixels[$i+2]
            $data[$j+1]=$pixels[$i+1]
            $data[$j+2]=$pixels[$i]
            $data[$j+3]=255
            $j+=4
        }
    }
    [IO.File]::WriteAllBytes("$PSScriptRoot/../Icons/Shin_$key.raw",$data)
}
