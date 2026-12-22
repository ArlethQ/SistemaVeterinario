# Regenera las hojas de estilo de las vistas originales únicamente para la demo.
# No carga componentes de producción ni accede a datos.
$ErrorActionPreference = 'Stop'
$raiz = Split-Path -Parent $PSScriptRoot
$map = [ordered]@{
    inicio='Home'; pacientes='ClientesPacientes'; agenda='AgendaCitas'; ordenes='RecepcionOrdenes'
    triaje='TriajeIngreso'; anamnesis='FichaMedica'; historial='FichaMedica'; hospital='BandejaOrdenes'
    monitoreo='FichaHospitalizacion'; signos='EnfermeriaSignos'; anestesia='MonitorizacionAnestesia'
    evoluciones='EvolucionMedica'; transfusion='FichasClinicasComplementarias'; pausa='PausaSeguridad'
    protocolo='ProtocoloQuirurgico'; recuperacion='SalaRecuperacion'; documentos='AutorizacionesAlta'
    recordatorios='RecordatoriosGestion'; prefactura='ProformasFacturacion'; facturas='FacturasGeneradasNumerica'
    nuevafactura='FacturacionNumerica'; caja='CajaVeterinaria'; emisor='EmisorVeterinaria'; firma='FirmaVeterinaria'
    jaulas='JaulasAdministracion'; salas='SalasQuirofano'; usuarios='UsuariosAdministracion'
    roles='RolesAdministracion'; permisos='RolesPermisos'; auditoria='BitacoraAuditoria'
    perfil='MiPerfil'; planes='SuscripcionesVeterinaria'
}
$css = [System.Text.StringBuilder]::new()
[void]$css.AppendLine('/* Generado desde las hojas originales mediante scripts/Generate-DemoStyles.ps1. */')
function Agregar-Css($archivo) {
    $contenido = [IO.File]::ReadAllText((Join-Path $raiz $archivo))
    [void]$css.AppendLine(($contenido -replace '::deep\s*',''))
}
[void]$css.AppendLine('@scope (.demo-app) {')
Agregar-Css "Components/Layout/MainLayout.razor.css"
[void]$css.AppendLine('}')
[void]$css.AppendLine('@scope (.demo-sidebar) {')
Agregar-Css "Components/Layout/NavMenu.razor.css"
[void]$css.AppendLine('}')
foreach($entrada in $map.GetEnumerator()){
    [void]$css.AppendLine("@scope (.demo-vista-$($entrada.Key)) {")
    Agregar-Css "Components/Pages/$($entrada.Value).razor.css"
    [void]$css.AppendLine('}')
}
[IO.File]::WriteAllText((Join-Path $raiz 'wwwroot/demo-vistas-originales.css'),$css.ToString())