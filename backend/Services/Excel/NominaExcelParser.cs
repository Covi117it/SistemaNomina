using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using ExcelDataReader;
using backend.Common;
using backend.DTOs;

namespace backend.Services.Excel
{
    public static class NominaExcelParser
    {
        private static readonly string[] ColumnasCodigo =
        {
            "CODIGO EMPLEADO", "CODIGO DEL EMPLEADO", "CODIGO", "CODIGO_EMPLEADO",
            "COD", "COD.", "COD EMPLEADO", "COD. EMP.", "COD EMP",
            "NO. EMPLEADO", "NUMERO EMPLEADO", "# EMPLEADO", "ID EMPLEADO", "ID"
        };

        private static readonly string[] ColumnasMontoRegalia =
        {
            "TOTAL A RECIBIR", "MONTO A RECIBIR", "REGALIA A PAGAR", "SALARIO DE NAVIDAD",
            "REGALIA PASCUAL", "REGALIA NAVIDENA", "MONTO REGALIA", "REGALIA",
            "DOBLE SUELDO", "SALARIO 13", "MONTO A PAGAR", "TOTAL A PAGAR",
            "MONTO", "IMPORTE", "VALOR", "PAGO", "TOTAL"
        };

        private static readonly string[] ColumnasSueldoBase =
        {
            "SUELDO BASE", "SUELDO_BASE", "SALARIO BASE", "SALARIO_BASE",
            "SUELDO QUINCENAL", "SALARIO QUINCENAL", "SUELDO BRUTO", "SALARIO BRUTO",
            "SUELDO PERIODO", "SALARIO PERIODO", "MONTO PERIODO", "PERIODO",
            "SUELDO", "SALARIO", "DEVENGADO BASE", "MONTO BASE", "BASE",
            "MONTO", "IMPORTE", "VALOR", "PAGO"
        };

        private static readonly string[] ColumnasClavesMonetarias =
        {
            "PERIODO", "SUELDO", "SUELDO BASE", "SALARIO", "SALARIO BASE",
            "DEVENGADO", "TOTAL DEVENGADO", "SFS", "ARS", "AFP", "PENSION", "ISR",
            "TOTAL DEDUCCIONES", "DEDUCCIONES", "DESCUENTOS", "INCENTIVO",
            "NETO", "NETO A PAGAR", "MONTO", "MONTO REGALIA", "REGALIA",
            "REGALIA PASCUAL", "REGALIA NAVIDENA", "REGALIA A PAGAR", "SALARIO DE NAVIDAD",
            "DOBLE SUELDO", "SALARIO 13", "VALOR", "IMPORTE", "PAGO",
            "MONTO A PAGAR", "TOTAL A PAGAR", "TOTAL A RECIBIR", "MONTO A RECIBIR", "TOTAL"
        };

        private static readonly string[] PrefijosFilaPie =
        {
            "TOTAL", "GRAN TOTAL", "SUBTOTAL", "SUMA", "RESUMEN",
            "ELABORADO POR", "APROBADO POR", "REVISADO POR", "AUTORIZADO POR",
            "PREPARADO POR", "FIRMA", "NOTA:", "OBSERVACION"
        };

        public static List<NominaItemDto> Parse(Stream stream)
        {
            Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

            using (var reader = ExcelReaderFactory.CreateReader(stream))
            {
                do
                {
                    var items = ParseHojaActual(reader);
                    if (items.Count > 0)
                    {
                        return items;
                    }
                } while (reader.NextResult());
            }

            return new List<NominaItemDto>();
        }

        private static List<NominaItemDto> ParseHojaActual(IExcelDataReader reader)
        {
            var listaNomina = new List<NominaItemDto>();
            var colMap = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            bool mapaCreado = false;
            bool esRegaliaPascual = TipoPagoNomina.EsConceptoRegalia(reader.Name);
            bool indicaNominaQuincenal = EsTextoNominaQuincenal(reader.Name);
            int filasEscaneadas = 0;

            while (reader.Read())
            {
                filasEscaneadas++;

                if (!mapaCreado)
                {
                    var rowMap = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
                    for (int i = 0; i < reader.FieldCount; i++)
                    {
                        var header = reader.GetValue(i)?.ToString()?.Trim();
                        if (!string.IsNullOrEmpty(header))
                        {
                            if (TipoPagoNomina.EsConceptoRegalia(header)) esRegaliaPascual = true;
                            if (EsTextoNominaQuincenal(header)) indicaNominaQuincenal = true;

                            string key = ExcelHelper.NormalizarNombreColumna(header);
                            if (!rowMap.ContainsKey(key)) rowMap[key] = i;
                            if (!colMap.ContainsKey(key)) colMap[key] = i;
                        }
                    }

                    bool tieneCodigoEnFila = TieneAlgunaClave(rowMap, ColumnasCodigo);
                    bool tieneMonetariaEnFila = TieneAlgunaClave(rowMap, ColumnasClavesMonetarias);
                    bool tieneCodigo = TieneAlgunaClave(colMap, ColumnasCodigo);
                    bool tieneMonetaria = TieneAlgunaClave(colMap, ColumnasClavesMonetarias);

                    // Exigir columna de código + columna monetaria para evitar activación prematura en encabezados de 2 niveles
                    if (tieneCodigoEnFila && tieneMonetariaEnFila)
                    {
                        // La fila actual es la cabecera real: descartar títulos superiores (evita que "REGALÍA PASCUAL" en A1 contamine colMap)
                        colMap = new Dictionary<string, int>(rowMap, StringComparer.OrdinalIgnoreCase);
                        mapaCreado = true;
                    }
                    else if (tieneCodigo && tieneMonetaria)
                    {
                        if (tieneCodigoEnFila)
                        {
                            foreach (var kv in rowMap)
                            {
                                colMap[kv.Key] = kv.Value;
                            }
                        }
                        mapaCreado = true;
                    }
                    else if (filasEscaneadas >= 15)
                    {
                        mapaCreado = true;
                    }

                    if (mapaCreado && !esRegaliaPascual && !indicaNominaQuincenal)
                    {
                        bool tieneColumnaRegalia =
                            colMap.ContainsKey("MONTO REGALIA") || colMap.ContainsKey("REGALIA") ||
                            colMap.ContainsKey("REGALIA PASCUAL") || colMap.ContainsKey("REGALIA NAVIDENA") ||
                            colMap.ContainsKey("REGALIA A PAGAR") || colMap.ContainsKey("SALARIO DE NAVIDAD") ||
                            colMap.ContainsKey("DOBLE SUELDO") || colMap.ContainsKey("SALARIO 13");

                        bool soloCodigoYMonto = colMap.ContainsKey("MONTO") &&
                            !colMap.ContainsKey("SFS") && !colMap.ContainsKey("AFP") && !colMap.ContainsKey("ISR") &&
                            !colMap.ContainsKey("SUELDO BASE") && !colMap.ContainsKey("TOTAL DEDUCCIONES");

                        if (tieneColumnaRegalia || soloCodigoYMonto)
                        {
                            esRegaliaPascual = true;
                        }
                    }
                    continue;
                }

                string? codigo = ExcelHelper.ObtenerValorString(reader, colMap, ColumnasCodigo);
                if (string.IsNullOrWhiteSpace(codigo)) continue;

                string codigoNorm = ExcelHelper.NormalizarNombreColumna(codigo);
                if (EsFilaPieOInvalida(codigoNorm)) continue;

                decimal sueldoBaseParsed = esRegaliaPascual
                    ? ObtenerMontoRegalia(reader, colMap)
                    : ExcelHelper.ObtenerValorDecimal(reader, colMap, ColumnasSueldoBase);

                decimal totalDevengadoParsed = ExcelHelper.ObtenerValorDecimal(reader, colMap,
                    "TOTAL DEVENGADO", "TOTAL_DEVENGADO", "DEVENGADO", "DEVENGADOS",
                    "TOTAL DEVENGADOS", "MONTO DEVENGADO", "DEVENGADO TOTAL", "TOTAL BRUTO", "BRUTO");

                decimal incentivo = ExcelHelper.ObtenerValorDecimal(reader, colMap, "INCENTIVO", "INCENTIVOS", "BONO", "BONIFICACION");
                decimal reembolso = ExcelHelper.ObtenerValorDecimal(reader, colMap, "REEMBOLSO", "REEMBOLSOS", "VIATICOS", "DIETAS");
                decimal horasExtras = ExcelHelper.ObtenerValorDecimal(reader, colMap, "HORAS EXTRAS", "HORASEXTRAS", "HORAS_EXTRAS", "EXTRAS", "H. EXTRAS");

                if (sueldoBaseParsed <= 0 && totalDevengadoParsed > 0)
                {
                    sueldoBaseParsed = Math.Max(0m, totalDevengadoParsed - (incentivo + reembolso + horasExtras));
                }
                else if (totalDevengadoParsed <= 0 && sueldoBaseParsed > 0)
                {
                    totalDevengadoParsed = sueldoBaseParsed + incentivo + reembolso + horasExtras;
                }

                decimal sfs = ExcelHelper.ObtenerValorDecimal(reader, colMap,
                    "SFS", "S.F.S.", "ARS", "A.R.S.", "SEGURO FAMILIAR DE SALUD", "SEGURO SALUD", "SALUD", "TSS SFS", "SFS EMPLEADO", "SEGURO DE SALUD");
                decimal afp = ExcelHelper.ObtenerValorDecimal(reader, colMap,
                    "AFP", "A.F.P.", "PENSION", "PENSIONES", "FONDO DE PENSIONES", "FONDO DE PENSION", "TSS AFP", "AFP EMPLEADO");
                decimal isr = ExcelHelper.ObtenerValorDecimal(reader, colMap,
                    "ISR", "I.S.R.", "IMPUESTO SOBRE LA RENTA", "RETENCION ISR", "RETENCION DE ISR", "IMPUESTO", "DGII", "RETENCION DGII", "IMPUESTO SOBRE RENTA");
                decimal prestamo = ExcelHelper.ObtenerValorDecimal(reader, colMap, "PRESTAMO", "PRESTAMOS", "ADELANTO", "ADELANTOS", "ANTICIPO", "ANTICIPOS");
                decimal cuotaCumpleanos = ExcelHelper.ObtenerValorDecimal(reader, colMap, "CUOTA CUMPLEAÑOS", "CUOTA CUMPLEANOS", "CUMPLEAÑOS", "CUMPLEANOS", "FONDO CUMPLEAÑOS", "FONDO CUMPLEANOS");
                decimal seguroVehiculo = ExcelHelper.ObtenerValorDecimal(reader, colMap, "SEGURO VEHICULO", "SEGURO_VEHICULO", "SEGURO VEHICULAR", "VEHICULO");
                decimal seguroMedico = ExcelHelper.ObtenerValorDecimal(reader, colMap, "SEGURO MEDICO", "SEGURO_MEDICO", "SEGURO COMPLEMENTARIO", "SEGURO MEDICO COMPLEMENTARIO", "PLAN COMPLEMENTARIO");

                decimal totalDeduccionesParsed = ExcelHelper.ObtenerValorDecimal(reader, colMap,
                    "TOTAL DEDUCCIONES", "TOTAL DEDUCCION", "TOTAL_DEDUCCIONES", "DEDUCCIONES", "DEDUCCION",
                    "TOTAL DESCUENTOS", "TOTAL DESCUENTO", "DESCUENTOS", "DESCUENTO",
                    "TOTAL RETENCIONES", "RETENCIONES", "RETENCION", "TOTAL DEDUCCION GENERAL");

                decimal sumaDeduccionesIndividuales = sfs + afp + isr + prestamo + cuotaCumpleanos + seguroVehiculo + seguroMedico;
                decimal totalDeduccionesFinal = totalDeduccionesParsed > 0 ? totalDeduccionesParsed : sumaDeduccionesIndividuales;

                decimal netoParsed = ExcelHelper.ObtenerValorDecimal(reader, colMap,
                    "NETO A PAGAR", "NETO_A_PAGAR", "NETO", "TOTAL NETO", "SUELDO NETO", "SALARIO NETO", "MONTO A PAGAR", "VALOR A PAGAR", "NETO PAGADO");

                if (totalDeduccionesFinal <= 0 && totalDevengadoParsed > 0 && netoParsed > 0 && totalDevengadoParsed > netoParsed)
                {
                    totalDeduccionesFinal = totalDevengadoParsed - netoParsed;
                }

                if (netoParsed <= 0 && totalDevengadoParsed > 0)
                {
                    netoParsed = Math.Max(0m, totalDevengadoParsed - totalDeduccionesFinal);
                }

                string quincenaParsed = esRegaliaPascual
                    ? TipoPagoNomina.RegaliaPascual
                    : ExcelHelper.ObtenerValorString(reader, colMap, "QUINCENA", "QUINCENA A", "PERIODO QUINCENA") ?? string.Empty;

                if (esRegaliaPascual)
                {
                    totalDevengadoParsed = sueldoBaseParsed;
                    totalDeduccionesFinal = 0m;
                    netoParsed = sueldoBaseParsed;
                    sfs = afp = isr = prestamo = cuotaCumpleanos = seguroVehiculo = seguroMedico = 0m;
                    incentivo = reembolso = horasExtras = 0m;
                }

                listaNomina.Add(new NominaItemDto
                {
                    CodigoEmpleado = codigo.Trim(),
                    SueldoBase = sueldoBaseParsed,
                    TotalDevengado = totalDevengadoParsed,
                    Quincena = quincenaParsed,
                    Incentivo = incentivo,
                    Reembolso = reembolso,
                    HorasExtras = horasExtras,
                    Prestamo = prestamo,
                    CuotaCumpleanos = cuotaCumpleanos,
                    SeguroVehiculo = seguroVehiculo,
                    SeguroMedico = seguroMedico,
                    Sfs = sfs,
                    Afp = afp,
                    Isr = isr,
                    TotalDeducciones = totalDeduccionesFinal,
                    NetoAPagar = netoParsed
                });
            }

            return listaNomina;
        }

        private static decimal ObtenerMontoRegalia(IExcelDataReader reader, Dictionary<string, int> colMap)
        {
            decimal monto = ExcelHelper.ObtenerValorDecimal(reader, colMap, ColumnasMontoRegalia);
            if (monto > 0) return monto;
            return ExcelHelper.ObtenerValorDecimal(reader, colMap, ColumnasSueldoBase);
        }

        private static bool TieneAlgunaClave(Dictionary<string, int> map, string[] claves)
        {
            foreach (var clave in claves)
            {
                if (map.ContainsKey(ExcelHelper.NormalizarNombreColumna(clave)))
                {
                    return true;
                }
            }
            return false;
        }

        private static bool EsTextoNominaQuincenal(string? texto)
        {
            if (string.IsNullOrWhiteSpace(texto)) return false;
            string norm = ExcelHelper.NormalizarNombreColumna(texto);
            return norm.Contains("NOMINA") || norm.Contains("QUINCENA") || norm.Contains("1Q") || norm.Contains("2Q");
        }

        private static bool EsFilaPieOInvalida(string codigoNorm)
        {
            return PrefijosFilaPie.Any(p => codigoNorm.StartsWith(p, StringComparison.OrdinalIgnoreCase));
        }
    }
}
