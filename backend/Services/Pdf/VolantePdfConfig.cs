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

        public static VolantePdfConfig RegaliaPascual => new(
            TituloEncabezado: "COMPROBANTE DE PAGO — REGALÍA PASCUAL",
            EtiquetaSueldoBase: "REGALÍA PASCUAL (SALARIO DE NAVIDAD)",
            PrefijoPiePagina: "Pago de regalía pascual correspondiente a",
            OcultarDeducciones: true,
            NotaExencion: "Exento de retenciones de ley (SFS, AFP e ISR) conforme al Código de Trabajo de la República Dominicana."
        );
    }
}
