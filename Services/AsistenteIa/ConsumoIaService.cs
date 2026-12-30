using HosvetKardex.Web.Data;
using HosvetKardex.Web.Models;

namespace HosvetKardex.Web.Services.AsistenteIa;

/// <summary>Consumo del asistente IA por empresa y saldo estimado de OpenAI. Solo para superadministradores.</summary>
/// <remarks>
/// OpenAI no permite consultar el saldo prepago: se parte de lo que registra el superadministrador y se resta lo consumido.
/// El costo es un máximo: OpenAI cobra menos por el texto repetido y esa parte no se guarda.
/// </remarks>
public sealed class ConsumoIaService(ISqlDataService sql, SessionStateService session)
{
    public const decimal SaldoBajo = 5m;
    private const int DiasRitmo = 30;

    // USD por millón de tokens (entrada, salida). https://developers.openai.com/api/docs/pricing, revisado el 2026-12-28.
    private static readonly (string Modelo, decimal Entrada, decimal Salida)[] Precios =
    [
        ("gpt-4o-mini", 0.15m, 0.60m),
        ("gpt-4o", 2.50m, 10.00m)
    ];

    /// <summary>Un modelo sin precio conocido se calcula como el más caro, para no quedarse corto.</summary>
    internal static decimal Costo(string? modelo, long entrada, long salida)
    {
        var precio = Array.Find(Precios, p => EsModelo(modelo, p.Modelo));
        if (precio.Modelo is null) precio = Precios.MaxBy(p => p.Entrada);
        return (entrada * precio.Entrada + salida * precio.Salida) / 1_000_000m;
    }

    // "gpt-4o-2024-08-06" es gpt-4o; "gpt-4o-audio" no.
    private static bool EsModelo(string? modelo, string conocido) =>
        modelo is not null && (modelo == conocido || (modelo.StartsWith(conocido + "-", StringComparison.Ordinal) && char.IsDigit(modelo[conocido.Length + 1])));

    private static DateTime AhoraEcuador => DateTime.UtcNow.AddHours(-5);

    public static DateTime Hoy => AhoraEcuador.Date;

    /// <summary>El día, la semana (de lunes a domingo), el mes o el año en que cae esa fecha. El final no se incluye.</summary>
    public static (DateTime Desde, DateTime Hasta) Rango(PeriodoConsumoIa periodo, DateTime fecha)
    {
        var dia = fecha.Date;
        var lunes = dia.AddDays(-(((int)dia.DayOfWeek + 6) % 7));
        var mes = new DateTime(dia.Year, dia.Month, 1);
        var anio = new DateTime(dia.Year, 1, 1);
        return periodo switch
        {
            PeriodoConsumoIa.Dia => (dia, dia.AddDays(1)),
            PeriodoConsumoIa.Semana => (lunes, lunes.AddDays(7)),
            PeriodoConsumoIa.Anio => (anio, anio.AddYears(1)),
            _ => (mes, mes.AddMonths(1))
        };
    }

    private void ExigirSuperadministrador()
    {
        if (!session.EsSuperadministrador) throw new UnauthorizedAccessException("Solo un superadministrador puede ver el consumo de IA.");
    }

    private sealed class FilaConsumo
    {
        public int IdEmpresa { get; set; }
        public string? Empresa { get; set; }
        public int IdUsuario { get; set; }
        public string? Usuario { get; set; }
        public string? Modelo { get; set; }
        public int Preguntas { get; set; }
        public long Entrada { get; set; }
        public long Salida { get; set; }
        public DateTime UltimoUso { get; set; }
    }

    private sealed class FilaGasto
    {
        public string? Modelo { get; set; }
        public long Entrada { get; set; }
        public long Salida { get; set; }
        public DateTime Primero { get; set; }
    }

    /// <summary>Uso de cada empresa entre dos fechas (hora de Ecuador, sin incluir la última), de la que más gasta a la que menos.</summary>
    public async Task<List<ConsumoIaEmpresaDto>> ObtenerPorEmpresaAsync(DateTime desde, DateTime hasta)
    {
        ExigirSuperadministrador();
        var filas = await sql.QueryAsync<FilaConsumo>("""
            SELECT m.IdEmpresa, MAX(e.nombre) AS Empresa, c.IdUsuario, MAX(RTRIM(u.user_nombre)) AS Usuario, m.Modelo,
                   SUM(CASE WHEN m.Rol = 'user' THEN 1 ELSE 0 END) AS Preguntas,
                   SUM(CAST(ISNULL(m.PromptTokens, 0) AS BIGINT)) AS Entrada,
                   SUM(CAST(ISNULL(m.CompletionTokens, 0) AS BIGINT)) AS Salida,
                   MAX(m.FechaCreacion) AS UltimoUso
            FROM dbo.vt_ia_mensajes m
            INNER JOIN dbo.vt_ia_conversaciones c ON c.IdConversacion = m.IdConversacion
            LEFT JOIN dbo.EMPRESA e ON e.idEmpresa = m.IdEmpresa
            LEFT JOIN dbo.vt_usuarios u ON u.user_numero = c.IdUsuario
            WHERE m.FechaCreacion >= @Desde AND m.FechaCreacion < @Hasta
            GROUP BY m.IdEmpresa, c.IdUsuario, m.Modelo;
            """, new { Desde = desde.AddHours(5), Hasta = hasta.AddHours(5) });

        return filas.GroupBy(f => f.IdEmpresa).Select(g => new ConsumoIaEmpresaDto
        {
            IdEmpresa = g.Key,
            Nombre = g.First().Empresa is { Length: > 0 } nombre ? nombre.Trim() : $"Empresa {g.Key}",
            Preguntas = g.Sum(f => f.Preguntas),
            TokensEntrada = g.Sum(f => f.Entrada),
            TokensSalida = g.Sum(f => f.Salida),
            Costo = g.Sum(f => Costo(f.Modelo, f.Entrada, f.Salida)),
            UltimoUso = g.Max(f => f.UltimoUso).AddHours(-5),
            Usuarios = g.GroupBy(f => f.IdUsuario).Select(u => new ConsumoIaUsuarioDto
            {
                Nombre = u.First().Usuario is { Length: > 0 } usuario ? usuario : $"Usuario {u.Key}",
                Preguntas = u.Sum(f => f.Preguntas),
                Tokens = u.Sum(f => f.Entrada + f.Salida),
                Costo = u.Sum(f => Costo(f.Modelo, f.Entrada, f.Salida))
            }).OrderByDescending(u => u.Costo).ToList()
        }).OrderByDescending(e => e.Costo).ThenByDescending(e => e.Preguntas).ToList();
    }

    private async Task<List<FilaGasto>> GastoDesdeAsync(DateTime desdeUtc) =>
        (await sql.QueryAsync<FilaGasto>("""
            SELECT Modelo, SUM(CAST(ISNULL(PromptTokens, 0) AS BIGINT)) AS Entrada,
                   SUM(CAST(ISNULL(CompletionTokens, 0) AS BIGINT)) AS Salida, MIN(FechaCreacion) AS Primero
            FROM dbo.vt_ia_mensajes
            WHERE FechaCreacion >= @Desde AND PromptTokens > 0
            GROUP BY Modelo;
            """, new { Desde = desdeUtc })).ToList();

    public async Task<SaldoIaDto> ObtenerSaldoAsync()
    {
        ExigirSuperadministrador();
        var ritmo = await GastoDesdeAsync(DateTime.UtcNow.AddDays(-DiasRitmo));
        var saldo = new SaldoIaDto { TablaLista = await sql.ExecuteScalarAsync<int>("SELECT CASE WHEN OBJECT_ID('dbo.vt_ia_saldo', 'U') IS NULL THEN 0 ELSE 1 END;") == 1 };
        if (ritmo.Count > 0)
        {
            // Si se empezó a usar hace poco, se reparte entre los días de uso y no entre los 30.
            var dias = Math.Clamp((decimal)(DateTime.UtcNow - ritmo.Min(f => f.Primero)).TotalDays, 1m, DiasRitmo);
            saldo.GastoDiario = ritmo.Sum(f => Costo(f.Modelo, f.Entrada, f.Salida)) / dias;
        }
        if (!saldo.TablaLista) return saldo;

        saldo.Movimientos = (await sql.QueryAsync<MovimientoSaldoIaDto>("""
            SELECT IdMovimiento, Tipo, MontoUsd, Nota, NombreUsuario, Fecha, Anulado
            FROM dbo.vt_ia_saldo ORDER BY Fecha DESC, IdMovimiento DESC;
            """)).ToList();
        var vigentes = saldo.Movimientos.Where(m => !m.Anulado).ToList();
        if (vigentes.Count > 0)
        {
            // Se parte del último saldo real registrado; sin ninguno, de la primera recarga.
            int real = vigentes.FindIndex(m => m.Tipo == "SALDO");
            var cuentan = real >= 0 ? vigentes.Take(real + 1).ToList() : vigentes;
            var desde = cuentan[^1].Fecha;
            saldo.Desde = desde.AddHours(-5);
            saldo.GastadoDesde = (await GastoDesdeAsync(desde)).Sum(f => Costo(f.Modelo, f.Entrada, f.Salida));
            saldo.Saldo = cuentan.Sum(m => m.MontoUsd) - saldo.GastadoDesde;
            if (saldo.GastoDiario > 0) saldo.DiasRestantes = (int)Math.Min(9999m, Math.Floor(Math.Max(0m, saldo.Saldo.Value) / saldo.GastoDiario));
        }
        foreach (var m in saldo.Movimientos) m.Fecha = m.Fecha.AddHours(-5);
        return saldo;
    }

    /// <summary>Devuelve el motivo si no se pudo registrar.</summary>
    public async Task<string?> RegistrarAsync(string tipo, decimal? monto, string? nota)
    {
        ExigirSuperadministrador();
        if (tipo is not ("RECARGA" or "SALDO")) return "Elige qué quieres registrar.";
        if (monto is null || monto < 0 || (tipo == "RECARGA" && monto == 0)) return "Escribe un valor en dólares.";
        if (monto > 100_000m) return "Revisa el valor: es demasiado alto.";
        var valor = Math.Round(monto.Value, 2, MidpointRounding.AwayFromZero);
        var texto = nota?.Trim();
        int filas = await sql.ExecuteAsync("""
            INSERT INTO dbo.vt_ia_saldo (Tipo, MontoUsd, Nota, IdUsuario, NombreUsuario)
            VALUES (@Tipo, @Monto, @Nota, @IdUsuario, @Nombre);
            """, new
        {
            Tipo = tipo, Monto = valor, Nota = string.IsNullOrEmpty(texto) ? null : texto[..Math.Min(200, texto.Length)],
            IdUsuario = session.IdUser, Nombre = session.NombreUsuario is { Length: > 160 } largo ? largo[..160] : session.NombreUsuario
        });
        if (filas == 0) return "No se pudo registrar. Inténtalo de nuevo.";
        await sql.RegistrarBitacoraAsync(FormattableString.Invariant($"Consumo de IA: {(tipo == "SALDO" ? "saldo real" : "recarga")} de {valor:F2} USD"), session.IdUser);
        return null;
    }

    public async Task<string?> AnularAsync(int idMovimiento)
    {
        ExigirSuperadministrador();
        if (await sql.ExecuteAsync("UPDATE dbo.vt_ia_saldo SET Anulado = 1 WHERE IdMovimiento = @Id AND Anulado = 0;", new { Id = idMovimiento }) == 0)
            return "Ese registro ya estaba anulado.";
        await sql.RegistrarBitacoraAsync($"Consumo de IA: registro de saldo {idMovimiento} anulado", session.IdUser);
        return null;
    }

    /// <summary>El primer día en que se usó el asistente, u hoy si nadie lo ha usado.</summary>
    public async Task<DateTime> ObtenerPrimerDiaAsync()
    {
        ExigirSuperadministrador();
        var primero = await sql.ExecuteScalarAsync<DateTime?>("SELECT MIN(FechaCreacion) FROM dbo.vt_ia_mensajes;");
        return primero?.AddHours(-5).Date ?? Hoy;
    }
}
