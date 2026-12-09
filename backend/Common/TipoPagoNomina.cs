using System;

namespace backend.Common
{
    public static class TipoPagoNomina
    {
        public const string PrimeraQuincena = "1Q";
        public const string SegundaQuincena = "2Q";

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
            return anio.HasValue
                ? $"Nómina Quincenal {q} - Mes {mes} {anio.Value}"
                : $"Nómina Quincenal {q} - Mes {mes}";
        }
    }
}
