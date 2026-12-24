# Rebuild demo-only styles from every real route in the demo catalog.
# No components, services, credentials or production data are loaded.
$ErrorActionPreference = 'Stop'
$raiz = Split-Path -Parent $PSScriptRoot
$catalogo = [IO.File]::ReadAllText((Join-Path $raiz 'Services/DemoCatalogoVistas.cs'))
$map = [ordered]@{}
$rutas = @{}
foreach ($archivo in Get-ChildItem (Join-Path $raiz 'Components/Pages') -Recurse -File -Filter '*.razor') {
    if ($archivo.Name -like 'Demo*') { continue }
    $contenido = [IO.File]::ReadAllText($archivo.FullName)
    foreach ($match in [regex]::Matches($contenido, '(?m)^@page\s+"/([^"{]+)')) {
        $rutas[$match.Groups[1].Value.TrimEnd('/')] = $archivo.FullName
    }
}
foreach ($match in [regex]::Matches($catalogo, '\["([^"\]]+)"\]\s*=\s*"([^"\]]+)"')) {
    $id = $match.Groups[1].Value; $ruta = $match.Groups[2].Value
    if (!$rutas.ContainsKey($ruta) -and $id -ne 'vacunas') { throw "No original route: $id ($ruta)" }
    $map[$id] = $rutas[$ruta]
}
# These routes delegate their visual content to a shared component.
$map['monitoreo'] = Join-Path $raiz 'Components/Pages/FichaHospitalizacion.razor'
$map['vacunas'] = Join-Path $raiz 'Components/Shared/CarnetVacunasPaciente.razor'
$map['recetas'] = Join-Path $raiz 'Components/Pages/RecetarioMedico.razor'
$css = [System.Text.StringBuilder]::new()
[void]$css.AppendLine('/* Generated from original views by scripts/Generate-DemoStyles.ps1; demo only. */')
function Append-Css([string]$contenido) {
    [void]$css.AppendLine(($contenido -replace '::deep\s*','' -replace '@@','@'))
}
[void]$css.AppendLine('@scope (.demo-app) {')
Append-Css ([IO.File]::ReadAllText((Join-Path $raiz 'Components/Layout/MainLayout.razor.css')))
[void]$css.AppendLine('}')
[void]$css.AppendLine('@scope (.demo-sidebar) {')
Append-Css ([IO.File]::ReadAllText((Join-Path $raiz 'Components/Layout/NavMenu.razor.css')))
[void]$css.AppendLine('}')
foreach ($entrada in $map.GetEnumerator()) {
    # Estas vistas renderizan el componente de produccion; Blazor aplica su CSS aislado directamente.
    if ($entrada.Key -in @('inicio','recordatorios','apuntes','expediente','vacunas','seguimiento','pausa','diario','mayor','balancecomprobacion','balancegeneral','estadoresultados','flujoefectivo','activoscategorias','activosreportes','intangiblescategorias','intangiblesreportes','catalogos','auditoria','miscompras','pagar','registrarpago','estadoproveedor','reportesinventario','plancuentas','activosregistro','intangiblesregistro','activosmovimientos','intangiblesmovimientos','consultorios','salas','jaulas','tiempos','infusiones','bodegas','activosdepreciacion','intangiblesamortizacion')) { continue }
    $pagina = $entrada.Value
    $contenido = [IO.File]::ReadAllText($pagina)
    [void]$css.AppendLine("/* $($entrada.Key): $([IO.Path]::GetFileName($pagina)) */")
    [void]$css.AppendLine("@scope (.demo-vista-$($entrada.Key)) {")
    if (Test-Path -LiteralPath "$pagina.css") { Append-Css ([IO.File]::ReadAllText("$pagina.css")) }
    foreach ($estilo in [regex]::Matches($contenido, '<style(?:\s[^>]*)?>([\s\S]*?)</style>')) {
        $literal = $estilo.Groups[1].Value
        if ($literal -match '@\(' -or $literal -match '@\{') { throw "Dynamic style must be adapted manually: $pagina" }
        Append-Css $literal
    }
    # Styles declared by the real financial page are scoped to that demo page.
    foreach ($estilo in [regex]::Matches($contenido, 'href="/_content/Simetric/(css/[^"?]+\.css)(?:\?[^\"]*)?"')) {
        $rutaCss = Join-Path (Join-Path $raiz 'Modules/FacturacionNumerica/wwwroot') $estilo.Groups[1].Value
        if (!(Test-Path -LiteralPath $rutaCss)) { throw "Missing shared CSS: $rutaCss" }
        Append-Css ([IO.File]::ReadAllText($rutaCss))
    }
    [void]$css.AppendLine('}')
}
[IO.File]::WriteAllText((Join-Path $raiz 'wwwroot/demo-vistas-originales.css'),($css.ToString() -replace '(?m)[ \t]+(?=\r?$)',''))
Write-Output "Original visual sources mapped: $($map.Count)"