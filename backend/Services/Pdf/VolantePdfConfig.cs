namespace backend.Services.Pdf
{
    public record VolantePdfConfig(
        string TituloEncabezado,
        string EtiquetaSueldoBase,
        string PrefijoPiePagina,
        bool OcultarDeducciones = false,
        string? NotaExencion = null
    )
    {
        public static VolantePdfConfig NominaQuincenal => new(
            TituloEncabezado: "COMPROBANTE DE PAGO DE NÓMINA",
            EtiquetaSueldoBase: "SUELDO QUINCENAL",
            PrefijoPiePagina: "Pago de nómina correspondiente a"
        );
    }
}
