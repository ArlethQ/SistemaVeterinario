using System.Text.Json;

namespace HosvetKardex.Web.Services.AsistenteIa;

// Dosis de medicamentos: solo las de la tabla, ya calculadas para el peso.
public sealed partial class AsistenteIaToolsService
{
    internal const string ConsultarDosis = "consultar_dosis";
    private const int MaxFarmacos = 6;

    private static OpenAiToolDefinition ToolDosis => new()
    {
        Name = ConsultarDosis,
        Description = "Dosis de medicamentos para perros y gatos, de Plumb 2010 y fichas oficiales, ya calculadas para el peso. Es la ÚNICA fuente permitida: llámala SIEMPRE antes de escribir una dosis, aunque creas saberla o ya se haya dicho en la conversación.",
        ParametersSchema = OpenAiClientService.ParseSchema("""
            {
              "type": "object",
              "properties": {
                "farmacos": { "type": "array", "items": { "type": "string" }, "description": "Principio activo, bien escrito, de cada medicamento que vayas a nombrar con su dosis. Un combinado es uno solo: 'amoxicilina + ácido clavulánico'." },
                "especie": { "type": "string", "enum": ["perro", "gato", "otra"], "description": "La del paciente o el caso. Omítela si no se sabe." },
                "peso": { "type": "number", "description": "Kilos del animal, solo si lo dijo el usuario o consta en el expediente." },
                "presentacion": { "type": "string", "description": "Lo que trae el producto, solo si lo dijo: '1,5 mg/ml', 'al 2%', 'tabletas de 50 mg'." }
              },
              "required": ["farmacos"]
            }
            """)
    };

    private async Task<ResultadoEjecucionToolIa> EjecutarConsultarDosisAsync(JsonElement args, int idEmpresa)
    {
        var pedidos = args.TryGetProperty("farmacos", out var lista) && lista.ValueKind == JsonValueKind.Array
            ? lista.EnumerateArray().Where(f => f.ValueKind == JsonValueKind.String).Select(f => f.GetString()!.Trim()).Where(f => f.Length > 0)
                .Distinct(StringComparer.OrdinalIgnoreCase).Take(MaxFarmacos).ToList()
            : [];
        if (pedidos.Count == 0) return RespuestaError("Indica en `farmacos` el principio activo.");

        var especie = LeerTexto(args, "especie").ToLowerInvariant();
        if (especie == "otra")
            return new ResultadoEjecucionToolIa(JsonSerializer.Serialize(new
            {
                sinDosisRegistrada = "Solo hay dosis registradas para perros y gatos.",
                instruccion = "Dilo en una frase y no des ninguna cifra."
            }, JsonOptions), []);
        var codigoEspecie = especie switch { "perro" => "CAN", "gato" => "FEL", _ => null };
        var enviado = LeerDecimal(args, "peso");
        decimal? peso = enviado is { } kilos && DosisMedicamentosService.EsPesoPosible(kilos, codigoEspecie) ? kilos : null;
        var presentacion = DosisMedicamentosService.LeerPresentacion(LeerTexto(args, "presentacion"));

        var dosis = await dosisMedicamentos.ObtenerAsync(idEmpresa);
        var consultadas = new List<DosisConsultada>();
        var avisos = new List<string>();
        foreach (var pedido in pedidos)
        {
            var nombrados = DosisMedicamentosService.Nombrados(pedido, dosis).Select(n => n.Farmaco).ToList();
            if (nombrados.Count == 0)
            {
                var parecidos = DosisMedicamentosService.Parecidos(pedido, dosis);
                avisos.Add($"No hay una dosis registrada de {pedido}." + (parecidos.Count > 0 ? $" Sí de {string.Join(", ", parecidos)}: no es lo mismo, pregunta si es ese." : string.Empty));
            }
            foreach (var farmaco in nombrados)
            {
                var (suyas, aviso) = DosisMedicamentosService.Buscar(farmaco, codigoEspecie, peso, dosis);
                if (aviso is not null) avisos.Add(aviso);
                consultadas.AddRange(DosisMedicamentosService.Escribir(suyas, peso, presentacion).Select(c => c with { Pauta = c.Pauta.Replace("*", string.Empty) }));
            }
        }
        consultadas = consultadas.DistinctBy(c => c.Dosis.Codigo).ToList();

        var instruccion = new List<string>();
        if (consultadas.Count > 0)
            instruccion.Add("Copia estas cifras tal cual, sin redondearlas ni calcular otras, cada una con su unidad, su vía y su frecuencia. No añadas una duración que no esté. Da solo las que sirven para el caso y di para qué es cada una.");
        if (consultadas.Count > 0 && codigoEspecie is null) instruccion.Add("No se sabe la especie: pregúntala.");
        if (peso is null && consultadas.Exists(c => c.Dosis.Unidad.Contains("/kg", StringComparison.Ordinal))) instruccion.Add($"{(enviado is null ? "Falta el peso" : $"{DosisMedicamentosService.EscribirNumero(enviado.Value)} kg no puede ser su peso: dilo")}. Da la dosis por kg y pídelo en una frase.");
        if (avisos.Count > 0) instruccion.Add("De lo que está en `sinDosisRegistrada`, dilo y no des ninguna cifra, ni aproximada.");
        return new ResultadoEjecucionToolIa(JsonSerializer.Serialize(new
        {
            dosis = consultadas.Select(c => new
            {
                medicamento = c.Dosis.Farmaco,
                especie = DosisMedicamentosService.NombreEspecie(c.Dosis.Especie),
                paraQue = c.ParaQue,
                dosis = c.Texto,
                fuente = c.Dosis.FuenteGeneral
            }),
            sinDosisRegistrada = avisos.Count > 0 ? avisos : null,
            instruccion = string.Join(' ', instruccion)
        }, JsonExpediente), [], Dosis: consultadas);
    }
}
