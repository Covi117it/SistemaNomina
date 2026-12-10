using System;

namespace backend.Common
{
    public static class TipoPagoNomina
    {
        public const string PrimeraQuincena = "1Q";
        public const string SegundaQuincena = "2Q";
        public const string RegaliaPascual = "RP";

        public static bool EsRegaliaPascual(string? quincena) =>
            string.Equals(quincena?.Trim(), RegaliaPascual, StringComparison.OrdinalIgnoreCase);

        public static bool EsConceptoRegalia(string? concepto) =>
            !string.IsNullOrWhiteSpace(concepto) &&
            (concepto.Contains("REGALÍA", StringComparison.OrdinalIgnoreCase) ||
             concepto.Contains("REGALIA", StringComparison.OrdinalIgnoreCase) ||
             concepto.Contains("NAVIDAD", StringComparison.OrdinalIgnoreCase) ||
             concepto.Contains("NAVIDEÑ", StringComparison.OrdinalIgnoreCase) ||
             concepto.Contains("NAVIDEN", StringComparison.OrdinalIgnoreCase) ||
             concepto.Contains("DOBLE SUELDO", StringComparison.OrdinalIgnoreCase) ||
             concepto.Contains("SALARIO 13", StringComparison.OrdinalIgnoreCase) ||
             concepto.Contains("DECIMOTERCER", StringComparison.OrdinalIgnoreCase));

        public static string ObtenerQuincenaActual(DateTime? fecha = null)
        {
            var dt = fecha ?? DateTime.Now;
            return dt.Day <= 15 ? PrimeraQuincena : SegundaQuincena;
        }

        public static string NormalizarQuincena(string? quincena, DateTime? fecha = null)
        {
            return string.IsNullOrWhiteSpace(quincena)
                ? ObtenerQuincenaActual(fecha)
                : quincena.Trim().ToUpperInvariant();
        }

        public static string ConstruirConcepto(string quincena, int mes, int? anio = null)
        {
            string q = NormalizarQuincena(quincena);
            if (EsRegaliaPascual(q))
            {
                int anioFinal = anio ?? DateTime.Now.Year;
                return $"Regalía Pascual - Diciembre {anioFinal}";
            }

            return anio.HasValue
                ? $"Nómina Quincenal {q} - Mes {mes} {anio.Value}"
                : $"Nómina Quincenal {q} - Mes {mes}";
        }
    }
}
