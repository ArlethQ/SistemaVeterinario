using Simetric.Models;

namespace Simetric.Services;

public static class LimiteConsumidorFinal
{
    public const decimal Maximo = 50.00m;
    public const string Mensaje = "El total de una factura a Consumidor Final puede ser de hasta USD 50,00. Identifica al cliente para facturar este importe.";

    public static bool Excede(Cliente cliente, decimal total) =>
        total > Maximo &&
        (cliente.Tipoidentificacion?.Trim() == "07" ||
         new string((cliente.Numeroidentificacion ?? "").Where(char.IsDigit).ToArray()) == "9999999999999");
}
