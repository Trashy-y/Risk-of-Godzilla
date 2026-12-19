# Run with PowerShell on Windows. Rebuilds Unity's bottom-up RGBA skill textures.
using namespace System.Windows
using namespace System.Windows.Media
using namespace System.Windows.Media.Imaging
$ErrorActionPreference='Stop'
Add-Type -AssemblyName PresentationCore,PresentationFramework
function Paint-Path($fill,$path,$edge=$null,$width=1){
    $pen=if($edge){[Pen]::new([Brush]$edge,$width)}
    $dc.DrawGeometry([Brush]$fill,$pen,[Geometry]::Parse($path))
}
function Paint-Disc($fill,$x,$y,$r){
    $dc.DrawEllipse([Brush]$fill,$null,[Point]::new($x,$y),$r,$r)
}
function Paint-Flare($x,$y,$r,$color){
    $brush=[RadialGradientBrush]::new([Color]$color,[Color]('#00'+$color.Substring(3)))
    $dc.DrawEllipse($brush,$null,[Point]::new($x,$y),$r,$r)
}
$ink='#071323'
$blue='#277EE8'
$ice='#6CE1FF'
$white='#F4FEFF'
$gold='#FFD674'
$fire='#FF7039'
foreach($key in 'CLAW','TAIL','STOMP','KICK','BEAM','BLAST','Passive'){
    $v=[DrawingVisual]::new()
    $dc=$v.RenderOpen()
    $dc.PushTransform([ScaleTransform]::new(5.12,5.12))
    Paint-Path $ink 'M0 0H100V100H0Z'
    Paint-Flare 52 50 61 '#CF184F8B'
    Paint-Path '#371B75C8' 'M0 64L64 0H73L0 81Z M24 100L100 13V22Z M56 100L100 53V55Z M0 44L49 0H51Z'
    switch ($key){
    CLAW {
        Paint-Flare 48 49 45 '#DC0068E8'
        foreach($i in 0..2){
            $dc.PushTransform([TranslateTransform]::new(19*$i,3*$i))
            Paint-Path $blue 'M4 86Q8 34 55 5L36 31L40 29Q19 54 4 86Z' $ink 2
            Paint-Path $ice 'M4 86Q9 37 55 5L32 33L36 31Q19 51 4 86Z'
            Paint-Path $white 'M6 79Q15 38 51 9Q21 42 6 79Z'
            $dc.Pop()
        }
        Paint-Path $white 'M13 33L14 22L8 17L17 19L23 9L22 20L29 23L19 24Z M72 74L87 55L81 69Z M65 87L71 79L70 86Z'
    }
    TAIL {
        Paint-Flare 44 55 46 '#BF0073EA'
        Paint-Path $ice 'M8 46Q33 10 81 23Q39 20 8 46Z M18 82Q48 98 80 69Q64 95 18 82Z'
        Paint-Path $ice 'M48 4L65 9L69 17L80 11L79 24L92 23L88 34L98 42L91 48L94 59L86 59Q73 85 28 77Q0 72 8 54Q14 37 52 34Q18 43 21 54Q24 65 54 53Q80 39 48 4Z' $ink 2
        Paint-Path $blue 'M55 12Q91 30 76 53Q59 77 18 67Q53 70 64 45Q69 31 55 12Z'
        Paint-Path $white 'M48 4L63 10L72 28L66 23Q78 42 57 54Q75 36 48 4Z M9 55Q15 40 46 35Q17 44 17 54Q16 65 40 65Q6 69 9 55Z M69 17L80 11L77 21Z M80 25L92 23L85 30Z'
        Paint-Path $ink 'M63 28L78 25L65 32Z M64 42L81 39L63 46Z M56 53L71 58L52 56Z'
    }
    STOMP {
        Paint-Flare 50 72 48 '#F4FE5114'
        Paint-Path $ice 'M13 15L20 44L23 10Z M80 8L81 42L88 18Z M8 33L16 49L12 33Z'
        Paint-Path $fire 'M4 88L22 74L3 52L37 65L51 49L72 63L96 48L83 72L99 87L63 79L54 98L39 80Z'
        Paint-Path $gold 'M6 78L26 70L13 60L48 69L89 58L76 71L95 77L63 76L72 91L50 77L30 93L34 76Z'
        Paint-Path $ice 'M32 3L69 3L67 30L78 43L82 61L72 68L29 68L18 62L23 43L33 31Z' $ink 3
        Paint-Path $blue 'M36 4L59 4L51 23L62 19L48 39L73 44L78 59L24 58L28 42L39 32Z'
        Paint-Path $ink 'M22 59Q25 39 35 47Q48 34 58 45Q71 37 80 60L70 68H29Z'
        Paint-Path $white 'M23 69Q23 48 34 50L38 63Z M39 71Q38 45 50 47L56 64Z M59 68Q55 45 67 48L76 65Z M33 4L44 4L35 31L25 42L34 29Z'
    }
    KICK {
        Paint-Flare 74 64 42 '#DEEE4917'
        Paint-Path $gold 'M76 93L69 74L47 80L63 65L46 49L69 53L83 29L82 54L98 51L86 67L96 83L80 75Z'
        Paint-Path $ice 'M3 36L38 63L5 44Z M8 58L49 79L22 71Z M1 17L24 32L7 27Z'
        $dc.PushTransform([RotateTransform]::new(24,50,50))
        foreach($i in 0,1){
            $dc.PushTransform([TranslateTransform]::new(($i*7-5),($i*25-12)))
            Paint-Path $ice 'M6 39L44 33L58 36L62 25L74 19L70 29L81 25L76 36L83 34L76 46L75 56Q72 63 60 60L49 55L16 56Z' $ink 3
            Paint-Path $blue 'M10 43L40 40L56 44L64 35L61 49L72 55L63 58L46 52L22 53Z'
            Paint-Path $white 'M8 39L44 33L55 37L34 37Z M60 33L63 25L74 19L69 29Z M68 39L71 30L81 25L75 36Z M71 49L74 40L83 34L76 46Z'
            $dc.Pop()
        }
        $dc.Pop()
    }
    BEAM {
        Paint-Flare 35 65 50 '#FF009DFF'
        Paint-Path $blue 'M13 83L86 0H100V34Z'
        Paint-Path $ice 'M16 82L92 0H100V24Z M12 59L64 10L44 24Z M49 80L98 32L85 51Z'
        Paint-Path $white 'M20 79L100 2V16Z M24 95L20 83L4 81L16 74L8 53L25 68L37 39L33 68L58 63L33 78L45 88L29 84Z'
        Paint-Path $ice 'M5 65L5 44L10 54Z M45 95L73 77L61 89Z'
    }
    BLAST {
        Paint-Flare 50 48 54 '#F5E8411A'
        Paint-Path $fire 'M3 16L24 25L17 4L37 21L50 0L58 19L86 4L78 29L97 24L82 52L68 54L58 75L96 84L51 88L4 82L39 73L32 54L12 51Z'
        Paint-Path $gold 'M10 44Q5 31 22 28Q23 14 37 17Q50 4 63 17Q79 13 80 28Q96 31 91 44Q88 55 72 52Q63 62 58 53L61 71L76 79H23L41 70L43 51Q30 61 26 51Q14 55 10 44Z' $ink 2
        Paint-Path $fire 'M12 42Q17 34 28 42Q36 33 47 42Q52 32 67 39Q80 31 89 42Q86 52 71 48Q63 58 54 47L58 73L41 77L46 47Q35 57 26 47Q17 51 12 42Z'
        Paint-Path $white 'M13 37Q14 29 25 31Q26 18 40 21Q51 9 63 20Q77 19 77 30Q70 24 62 28Q53 20 44 30Q31 26 27 37Q21 32 13 37Z M40 42L51 46L63 41L54 52L52 75L47 65L47 52Z M4 76Q11 68 33 69Q-8 79 50 83Q103 81 67 69Q90 69 96 76Q95 88 50 88Q7 88 4 76Z'
    }
    Passive {
        Paint-Flare 50 50 47 '#E200ACFF'
        Paint-Disc $ink 50 50 38
        Paint-Disc $ice 50 50 34
        Paint-Disc $blue 50 50 30
        Paint-Disc $ink 50 50 26
        foreach($angle in 0,120,240){
            $dc.PushTransform([RotateTransform]::new($angle,50,50))
            Paint-Path $white 'M26 9Q50 -1 74 9L58 35Q50 31 42 35Z' $ink 2
            Paint-Path $ice 'M31 12L58 12L46 31L42 32Z'
            $dc.Pop()
        }
        Paint-Flare 50 50 25 '#FFFF9625'
        Paint-Disc $gold 50 50 12
        Paint-Disc $white 50 50 7
    }
    }
    Paint-Path $null 'M1 1H99V99H1Z' '#5984B0' 2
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
    [IO.File]::WriteAllBytes("$PSScriptRoot/../Icons/$key.raw",$data)
}
