using System.Globalization;

namespace HosvetKardex.Web.Services;

public sealed partial class MovilAccesoService
{
    public sealed class CarnetDigitalMovilDto
    {
        public int Nhcl { get; set; }
        public int Folio { get; set; }
        public string Nombre { get; set; } = "";
        public string Especie { get; set; } = "";
        public string Raza { get; set; } = "";
        public string Sexo { get; set; } = "";
        public string Color { get; set; } = "";
        public string Microchip { get; set; } = "";
        public string FechaNacimiento { get; set; } = "";
        public bool Castrado { get; set; }
        public string TipoSangre { get; set; } = "";
        public string Temperamento { get; set; } = "";
        public string EstadoVacunas { get; set; } = "";
        public string EstadoDesparasitacion { get; set; } = "";
        public int TotalVacunas { get; set; }
        public int TotalDesparasitaciones { get; set; }
        public string TutorNombre { get; set; } = "";
        public string TutorCedula { get; set; } = "";
        public string TutorTelefono { get; set; } = "";
        public string TutorCorreo { get; set; } = "";
        public string HospitalNombre { get; set; } = "";
        public string HospitalRuc { get; set; } = "";
        public string QrBase64 { get; set; } = "";
    }

    public async Task<CarnetDigitalMovilDto?> CarnetDigitalAsync(AlcanceMovil a, int nhcl)
    {
        // La consulta vuelve a verificar el vínculo y la mascota; no usa contexto web compartido.
        var carnet = await db.QueryFirstOrDefaultAsync<CarnetDigitalMovilDto>($"""
            WITH aplicaciones AS (
                SELECT v.vacuna_id, v.vacuna_idprod, v.vacuna_fecha,
                       CONVERT(date,v.vacuna_revacunacion) AS proxima,
                       CASE WHEN UPPER(LTRIM(RTRIM(ISNULL(v.vacuna_tipo,'')))) LIKE '%DESPARASIT%'
                              OR UPPER(ISNULL(v.vacuna_tipo,'')) LIKE '%ANTIPARASIT%'
                              OR UPPER(ISNULL(v.vacuna_tipo,'')) LIKE '%EXTERN%' THEN 'D'
                            WHEN UPPER(LTRIM(RTRIM(ISNULL(v.vacuna_tipo,'')))) LIKE 'VACUN%'
                              OR LTRIM(RTRIM(ISNULL(v.vacuna_tipo,'')))='' THEN 'V'
                            ELSE 'O' END AS categoria
                FROM dbo.vt_vacunas v
                LEFT JOIN dbo.vt_ordenAtencion o ON o.ordenAten_id=v.vacuna_orden
                    AND o.ordenAten_nhcl=v.vacuna_nhcl
                WHERE v.vacuna_nhcl=@Nhcl
                  AND (o.ordenAten_id IS NOT NULL OR (ISNULL(v.vacuna_orden,0)=0 AND v.idEmpresa=@IdEmpresa))
                  AND (o.ordenAten_id IS NULL OR ({OrdenMovilSql}))
                  AND (v.idEmpresa=@IdEmpresa OR v.idEmpresa IS NULL)
                  AND ISNULL(v.vacuna_estado,'A')='A'
                  AND v.vacuna_fecha < DATEADD(day,1,CONVERT(date,DATEADD(hour,-5,SYSUTCDATETIME())))
            ), vigentes AS (
                SELECT *, ROW_NUMBER() OVER(PARTITION BY categoria,
                    CASE WHEN ISNULL(vacuna_idprod,0)>0 THEN vacuna_idprod ELSE -vacuna_id END
                    ORDER BY vacuna_fecha DESC,vacuna_id DESC) AS rn
                FROM aplicaciones
                WHERE categoria IN ('V','D')
            ), resumen AS (
                SELECT categoria, COUNT(*) AS total,
                    MAX(CASE WHEN rn=1 AND proxima < CONVERT(date,DATEADD(hour,-5,SYSUTCDATETIME())) THEN 1 ELSE 0 END) AS vencida,
                    MAX(CASE WHEN rn=1 AND proxima IS NULL THEN 1 ELSE 0 END) AS sinFecha
                FROM vigentes GROUP BY categoria
            )
            SELECT p.mas_nhcl AS Nhcl, ISNULL(NULLIF(p.mas_folioEmpresa,0),p.mas_nhcl) AS Folio,
                   RTRIM(ISNULL(p.mas_nombre,'')) AS Nombre,
                   RTRIM(ISNULL(es.especie_descripcion,'')) AS Especie,
                   RTRIM(ISNULL(r.des_raza,'')) AS Raza,
                   CASE RTRIM(ISNULL(p.mas_sexo,'')) WHEN 'H' THEN 'Hembra' WHEN 'M' THEN 'Macho' ELSE 'Indeterminado' END AS Sexo,
                   RTRIM(ISNULL(k.color,'')) AS Color, RTRIM(ISNULL(p.mas_microchip,'')) AS Microchip,
                   ISNULL(CONVERT(varchar(10),p.mas_fechanace,23),'') AS FechaNacimiento,
                   CAST(CASE WHEN RTRIM(ISNULL(p.mas_castrado,'N'))='S' THEN 1 ELSE 0 END AS bit) AS Castrado,
                   RTRIM(ISNULL(p.mas_tipo_sangre,'')) AS TipoSangre,
                   CASE RTRIM(ISNULL(p.mas_colortriaje,'')) WHEN 'red' THEN 'Agresivo' WHEN 'yellow' THEN 'Defensivo'
                       WHEN 'nervous' THEN N'Tímido' WHEN 'green' THEN 'Sociable' ELSE '' END AS Temperamento,
                   LTRIM(RTRIM(CONCAT(RTRIM(c.pa_nombres),' ',RTRIM(c.pa_apellidos)))) AS TutorNombre,
                   RTRIM(ISNULL(c.pa_cedula,'')) AS TutorCedula, RTRIM(ISNULL(c.pa_movil,'')) AS TutorTelefono,
                   RTRIM(ISNULL(c.pa_email,'')) AS TutorCorreo,
                   RTRIM(ISNULL(e.nombre,'')) AS HospitalNombre, RTRIM(ISNULL(e.ruc,'')) AS HospitalRuc,
                   ISNULL(rv.total,0) AS TotalVacunas, ISNULL(rd.total,0) AS TotalDesparasitaciones,
                   CASE WHEN rv.total IS NULL THEN 'Sin registros'
                        WHEN rv.vencida=1 THEN 'Refuerzo pendiente'
                        WHEN rv.sinFecha=1 THEN N'Sin próxima fecha registrada'
                        ELSE 'Refuerzos programados' END AS EstadoVacunas,
                   CASE WHEN rd.total IS NULL THEN 'Sin registros'
                        WHEN rd.vencida=1 THEN N'Aplicación pendiente'
                        WHEN rd.sinFecha=1 THEN N'Sin próxima fecha registrada'
                        ELSE 'Aplicaciones programadas' END AS EstadoDesparasitacion
            {TutorMovilSql}
            JOIN dbo.vt_pacientes p ON {MascotaMovilSql}
            LEFT JOIN dbo.vt_especie es ON es.especie_id=p.mas_especie AND (es.idEmpresa=v.IdEmpresa OR es.idEmpresa IS NULL)
            LEFT JOIN dbo.vt_razas r ON r.id_raza=p.mas_raza AND (r.idEmpresa=v.IdEmpresa OR r.idEmpresa IS NULL)
            LEFT JOIN dbo.vt_color k ON k.id=p.mas_color AND (k.idEmpresa=v.IdEmpresa OR k.idEmpresa IS NULL)
            LEFT JOIN resumen rv ON rv.categoria='V'
            LEFT JOIN resumen rd ON rd.categoria='D'
            WHERE v.IdVinculo=@IdVinculo AND v.IdAcceso=@IdAcceso AND v.Estado='A'
              AND v.IdEmpresa=@IdEmpresa AND v.PaCodigo=@PaCodigo AND p.mas_nhcl=@Nhcl;
            """, ParametrosMovil(a, nhcl));
        if (carnet is null) return null;

        // El QR solo identifica el carnet en la clínica: no incluye cédula, contacto,
        // datos clínicos, tokens de sesión ni enlaces públicos de acceso.
        var referencia = $"EFORPETS-CARNET|CLINICA:{carnet.HospitalNombre}|RUC:{carnet.HospitalRuc}|FOLIO:{carnet.Folio.ToString(CultureInfo.InvariantCulture)}";
        carnet.QrBase64 = "data:image/png;base64," + Convert.ToBase64String(reportExport.GenerarCodigoQrPng(referencia));
        return carnet;
    }
}
