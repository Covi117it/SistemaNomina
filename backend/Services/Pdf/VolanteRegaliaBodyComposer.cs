using QuestPDF.Fluent;
using QuestPDF.Helpers;
using backend.Models;

namespace backend.Services.Pdf
{
    public static class VolanteRegaliaBodyComposer
    {
        private const string PrimaryGreen = "#184E28";
        private const string AccentGreen = "#1E6B34";
        private const string LightCardBg = "#F4F7F4";
        private const string LightBorder = "#D1DDD2";
        private const string TextDark = "#1F2937";

        public static void Compose(ColumnDescriptor col, NominaDetalle detalle, VolantePdfConfig config)
        {
            decimal montoRegalia = detalle.NetoPagado > 0 ? detalle.NetoPagado : detalle.SueldoPeriodo;

            col.Item()
               .Background(Colors.White)
               .Border(1)
               .BorderColor(LightBorder)
               .CornerRadius(6)
               .Padding(14)
               .Column(body =>
               {
                   body.Item().Row(r =>
                   {
                       r.RelativeItem().AlignMiddle().Text(config.EtiquetaSueldoBase).Bold().FontSize(10f).FontColor(PrimaryGreen);
                       r.ConstantItem(130).AlignRight().Text(PdfHelpers.FormatearMonto(montoRegalia)).Bold().FontSize(11.5f).FontColor(TextDark);
                   });

                   if (!string.IsNullOrWhiteSpace(config.NotaExencion))
                   {
                       body.Item().PaddingTop(10)
                           .Background(LightCardBg)
                           .Border(1)
                           .BorderColor(LightBorder)
                           .CornerRadius(5)
                           .PaddingVertical(6)
                           .PaddingHorizontal(10)
                           .Text(config.NotaExencion)
                           .FontSize(8f)
                           .Italic()
                           .FontColor(Colors.Grey.Darken2);
                   }

                   body.Item().PaddingTop(14).Row(r =>
                   {
                       r.RelativeItem().AlignMiddle().Text("NETO PAGADO").Bold().FontSize(11f).FontColor(PrimaryGreen);
                       r.ConstantItem(130)
                        .Background(AccentGreen)
                        .CornerRadius(5)
                        .PaddingVertical(5)
                        .PaddingHorizontal(10)
                        .AlignRight()
                        .Text(PdfHelpers.FormatearMonto(montoRegalia))
                        .Bold()
                        .FontSize(12.5f)
                        .FontColor(Colors.White);
                   });

                   body.Item().PaddingTop(10)
                       .Text("Recibí a satisfacción y acepto en todas sus partes este pago.")
                       .FontSize(7.5f)
                       .Italic()
                       .FontColor(Colors.Grey.Darken1);
               });
        }
    }
}
