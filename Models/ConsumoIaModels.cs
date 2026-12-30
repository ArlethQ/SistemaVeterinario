namespace HosvetKardex.Web.Models;

public enum PeriodoConsumoIa { Dia, Semana, Mes, Anio }

public sealed class ConsumoIaUsuarioDto
{
    public string Nombre { get; set; } = string.Empty;
    public int Preguntas { get; set; }
    public long Tokens { get; set; }
    public decimal Costo { get; set; }
}

public sealed class ConsumoIaEmpresaDto
{
    public int IdEmpresa { get; set; }
    public string Nombre { get; set; } = string.Empty;
    public int Preguntas { get; set; }
    public long TokensEntrada { get; set; }
    public long TokensSalida { get; set; }
    public decimal Costo { get; set; }
    public DateTime? UltimoUso { get; set; }
    public List<ConsumoIaUsuarioDto> Usuarios { get; set; } = [];
}

public sealed class MovimientoSaldoIaDto
{
    public int IdMovimiento { get; set; }
    public string Tipo { get; set; } = string.Empty;
    public decimal MontoUsd { get; set; }
    public string? Nota { get; set; }
    public string? NombreUsuario { get; set; }
    public DateTime Fecha { get; set; }
    public bool Anulado { get; set; }
}

public sealed class SaldoIaDto
{
    /// <summary>Falso mientras no se ejecute scripts/sql/011-consumo-ia.sql.</summary>
    public bool TablaLista { get; set; }
    /// <summary>Nulo si nadie ha registrado todavía una recarga o el saldo real.</summary>
    public decimal? Saldo { get; set; }
    public DateTime? Desde { get; set; }
    public decimal GastadoDesde { get; set; }
    public decimal GastoDiario { get; set; }
    public int? DiasRestantes { get; set; }
    public List<MovimientoSaldoIaDto> Movimientos { get; set; } = [];
}
