using System;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Xml.Linq;
using AgendamentoPsicologico.Agendamentos.Application.UseCases;

namespace AgendamentoPsicologico.Agendamentos.Application.Exportacao
{
    // Gera uma planilha Excel (.xlsx / OpenXML) padrão sem dependências externas nem bibliotecas nativas,
    // compatível com Excel, LibreOffice e Google Sheets sem avisos de macro e imune a formula injection.
    public static class GeradorPlanilhaReceitaSaude
    {
        public const string ContentTypeXlsx = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

        private static readonly XNamespace MainNs = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
        private static readonly XNamespace RelNs = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
        private static readonly XNamespace PkgRelNs = "http://schemas.openxmlformats.org/package/2006/relationships";
        private static readonly XNamespace ContentTypesNs = "http://schemas.openxmlformats.org/package/2006/content-types";

        public static byte[] Gerar(FaturamentoResult faturamento)
        {
            using var stream = new MemoryStream();
            using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
            {
                EscreverXml(zip, "[Content_Types].xml", CriarContentTypes());
                EscreverXml(zip, "_rels/.rels", CriarPackageRels());
                EscreverXml(zip, "xl/workbook.xml", CriarWorkbook());
                EscreverXml(zip, "xl/_rels/workbook.xml.rels", CriarWorkbookRels());
                EscreverXml(zip, "xl/styles.xml", CriarStyles());
                EscreverXml(zip, "xl/worksheets/sheet1.xml", CriarPlanilha(faturamento));
            }

            return stream.ToArray();
        }

        public static string NomeArquivo(FaturamentoResult faturamento) =>
            faturamento.DataInicio == faturamento.DataFim
                ? $"receita-saude-{faturamento.DataInicio}.xlsx"
                : $"receita-saude-{faturamento.DataInicio}-a-{faturamento.DataFim}.xlsx";

        private static XDocument CriarContentTypes() => new(
            new XDeclaration("1.0", "UTF-8", "yes"),
            new XElement(ContentTypesNs + "Types",
                new XElement(ContentTypesNs + "Default",
                    new XAttribute("Extension", "rels"),
                    new XAttribute("ContentType", "application/vnd.openxmlformats-package.relationships+xml")),
                new XElement(ContentTypesNs + "Default",
                    new XAttribute("Extension", "xml"),
                    new XAttribute("ContentType", "application/xml")),
                new XElement(ContentTypesNs + "Override",
                    new XAttribute("PartName", "/xl/workbook.xml"),
                    new XAttribute("ContentType", "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml")),
                new XElement(ContentTypesNs + "Override",
                    new XAttribute("PartName", "/xl/worksheets/sheet1.xml"),
                    new XAttribute("ContentType", "application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml")),
                new XElement(ContentTypesNs + "Override",
                    new XAttribute("PartName", "/xl/styles.xml"),
                    new XAttribute("ContentType", "application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml"))));

        private static XDocument CriarPackageRels() => new(
            new XDeclaration("1.0", "UTF-8", "yes"),
            new XElement(PkgRelNs + "Relationships",
                new XElement(PkgRelNs + "Relationship",
                    new XAttribute("Id", "rId1"),
                    new XAttribute("Type", "http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument"),
                    new XAttribute("Target", "xl/workbook.xml"))));

        private static XDocument CriarWorkbook() => new(
            new XDeclaration("1.0", "UTF-8", "yes"),
            new XElement(MainNs + "workbook",
                new XAttribute(XNamespace.Xmlns + "r", RelNs),
                new XElement(MainNs + "sheets",
                    new XElement(MainNs + "sheet",
                        new XAttribute("name", "Receita Saúde"),
                        new XAttribute("sheetId", "1"),
                        new XAttribute(RelNs + "id", "rId1")))));

        private static XDocument CriarWorkbookRels() => new(
            new XDeclaration("1.0", "UTF-8", "yes"),
            new XElement(PkgRelNs + "Relationships",
                new XElement(PkgRelNs + "Relationship",
                    new XAttribute("Id", "rId1"),
                    new XAttribute("Type", "http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet"),
                    new XAttribute("Target", "worksheets/sheet1.xml")),
                new XElement(PkgRelNs + "Relationship",
                    new XAttribute("Id", "rId2"),
                    new XAttribute("Type", "http://schemas.openxmlformats.org/officeDocument/2006/relationships/styles"),
                    new XAttribute("Target", "styles.xml"))));

        // Estilos:
        // 0 = texto padrão
        // 1 = cabeçalho em negrito com preenchimento suave e borda inferior
        // 2 = moeda BRL ("R$ "#,##0.00)
        // 3 = rodapé de total (texto negrito + borda superior)
        // 4 = rodapé de total (moeda BRL negrito + borda superior)
        private static XDocument CriarStyles() => new(
            new XDeclaration("1.0", "UTF-8", "yes"),
            new XElement(MainNs + "styleSheet",
                new XElement(MainNs + "numFmts",
                    new XAttribute("count", "1"),
                    new XElement(MainNs + "numFmt",
                        new XAttribute("numFmtId", "164"),
                        new XAttribute("formatCode", "\"R$ \"#,##0.00"))),
                new XElement(MainNs + "fonts",
                    new XAttribute("count", "2"),
                    new XElement(MainNs + "font",
                        new XElement(MainNs + "sz", new XAttribute("val", "11")),
                        new XElement(MainNs + "name", new XAttribute("val", "Calibri"))),
                    new XElement(MainNs + "font",
                        new XElement(MainNs + "b"),
                        new XElement(MainNs + "sz", new XAttribute("val", "11")),
                        new XElement(MainNs + "name", new XAttribute("val", "Calibri")))),
                new XElement(MainNs + "fills",
                    new XAttribute("count", "3"),
                    new XElement(MainNs + "fill", new XElement(MainNs + "patternFill", new XAttribute("patternType", "none"))),
                    new XElement(MainNs + "fill", new XElement(MainNs + "patternFill", new XAttribute("patternType", "gray125"))),
                    new XElement(MainNs + "fill",
                        new XElement(MainNs + "patternFill",
                            new XAttribute("patternType", "solid"),
                            new XElement(MainNs + "fgColor", new XAttribute("rgb", "FFEDE4D8"))))),
                new XElement(MainNs + "borders",
                    new XAttribute("count", "3"),
                    new XElement(MainNs + "border"),
                    new XElement(MainNs + "border",
                        new XElement(MainNs + "bottom",
                            new XAttribute("style", "thin"),
                            new XElement(MainNs + "color", new XAttribute("rgb", "FFBFA995")))),
                    new XElement(MainNs + "border",
                        new XElement(MainNs + "top",
                            new XAttribute("style", "thin"),
                            new XElement(MainNs + "color", new XAttribute("rgb", "FF8B735B"))))),
                new XElement(MainNs + "cellStyleXfs",
                    new XAttribute("count", "1"),
                    new XElement(MainNs + "xf",
                        new XAttribute("numFmtId", "0"),
                        new XAttribute("fontId", "0"),
                        new XAttribute("fillId", "0"),
                        new XAttribute("borderId", "0"))),
                new XElement(MainNs + "cellXfs",
                    new XAttribute("count", "5"),
                    new XElement(MainNs + "xf", new XAttribute("numFmtId", "0"), new XAttribute("fontId", "0"), new XAttribute("fillId", "0"), new XAttribute("borderId", "0"), new XAttribute("xfId", "0")),
                    new XElement(MainNs + "xf", new XAttribute("numFmtId", "0"), new XAttribute("fontId", "1"), new XAttribute("fillId", "2"), new XAttribute("borderId", "1"), new XAttribute("xfId", "0"), new XAttribute("applyFont", "1"), new XAttribute("applyFill", "1"), new XAttribute("applyBorder", "1")),
                    new XElement(MainNs + "xf", new XAttribute("numFmtId", "164"), new XAttribute("fontId", "0"), new XAttribute("fillId", "0"), new XAttribute("borderId", "0"), new XAttribute("xfId", "0"), new XAttribute("applyNumberFormat", "1")),
                    new XElement(MainNs + "xf", new XAttribute("numFmtId", "0"), new XAttribute("fontId", "1"), new XAttribute("fillId", "0"), new XAttribute("borderId", "2"), new XAttribute("xfId", "0"), new XAttribute("applyFont", "1"), new XAttribute("applyBorder", "1")),
                    new XElement(MainNs + "xf", new XAttribute("numFmtId", "164"), new XAttribute("fontId", "1"), new XAttribute("fillId", "0"), new XAttribute("borderId", "2"), new XAttribute("xfId", "0"), new XAttribute("applyFont", "1"), new XAttribute("applyBorder", "1"), new XAttribute("applyNumberFormat", "1")))));

        private static XDocument CriarPlanilha(FaturamentoResult faturamento)
        {
            var sheetData = new XElement(MainNs + "sheetData");

            // Linha 1: Cabeçalho
            sheetData.Add(new XElement(MainNs + "row",
                new XAttribute("r", "1"),
                CelulaTexto("A1", "Nome Completo", estilo: 1),
                CelulaTexto("B1", "CPF", estilo: 1),
                CelulaTexto("C1", "Data", estilo: 1),
                CelulaTexto("D1", "Valor (R$)", estilo: 1)));

            // Linhas 2..N+1: Lançamentos pagos
            var linhaAtual = 2;
            foreach (var item in faturamento.Detalhes)
            {
                sheetData.Add(new XElement(MainNs + "row",
                    new XAttribute("r", linhaAtual),
                    CelulaTexto($"A{linhaAtual}", item.NomeCompleto, estilo: 0),
                    CelulaTexto($"B{linhaAtual}", item.Cpf, estilo: 0),
                    CelulaTexto($"C{linhaAtual}", item.Data, estilo: 0),
                    CelulaNumero($"D{linhaAtual}", item.Valor, estilo: 2)));
                linhaAtual++;
            }

            // Linha de totalização
            if (faturamento.Detalhes.Count > 0)
            {
                var ultimaLinhaDados = linhaAtual - 1;
                var rotuloQtd = faturamento.Detalhes.Count == 1
                    ? "1 sessão"
                    : $"{faturamento.Detalhes.Count} sessões";

                sheetData.Add(new XElement(MainNs + "row",
                    new XAttribute("r", linhaAtual),
                    CelulaTexto($"A{linhaAtual}", "Total", estilo: 3),
                    CelulaTexto($"B{linhaAtual}", string.Empty, estilo: 3),
                    CelulaTexto($"C{linhaAtual}", rotuloQtd, estilo: 3),
                    CelulaFormulaNumero($"D{linhaAtual}", $"SUM(D2:D{ultimaLinhaDados})", faturamento.Total, estilo: 4)));
            }

            var cols = new XElement(MainNs + "cols",
                new XElement(MainNs + "col", new XAttribute("min", "1"), new XAttribute("max", "1"), new XAttribute("width", "38"), new XAttribute("customWidth", "1")),
                new XElement(MainNs + "col", new XAttribute("min", "2"), new XAttribute("max", "2"), new XAttribute("width", "18"), new XAttribute("customWidth", "1")),
                new XElement(MainNs + "col", new XAttribute("min", "3"), new XAttribute("max", "3"), new XAttribute("width", "14"), new XAttribute("customWidth", "1")),
                new XElement(MainNs + "col", new XAttribute("min", "4"), new XAttribute("max", "4"), new XAttribute("width", "16"), new XAttribute("customWidth", "1")));

            return new XDocument(
                new XDeclaration("1.0", "UTF-8", "yes"),
                new XElement(MainNs + "worksheet",
                    cols,
                    sheetData));
        }

        // t="inlineStr" garante que o Excel trate o valor estritamente como texto literal (nunca executa fórmulas)
        private static XElement CelulaTexto(string referencia, string? valor, int estilo)
        {
            var textoLimpo = SanitizarXml(valor ?? string.Empty);
            var tElement = new XElement(MainNs + "t", textoLimpo);
            if (textoLimpo.Length > 0 && (char.IsWhiteSpace(textoLimpo[0]) || char.IsWhiteSpace(textoLimpo[^1])))
                tElement.Add(new XAttribute(XNamespace.Xml + "space", "preserve"));

            return new XElement(MainNs + "c",
                new XAttribute("r", referencia),
                new XAttribute("t", "inlineStr"),
                new XAttribute("s", estilo),
                new XElement(MainNs + "is", tElement));
        }

        private static XElement CelulaNumero(string referencia, decimal valor, int estilo) =>
            new(MainNs + "c",
                new XAttribute("r", referencia),
                new XAttribute("s", estilo),
                new XElement(MainNs + "v", valor.ToString("0.00", CultureInfo.InvariantCulture)));

        private static XElement CelulaFormulaNumero(string referencia, string formula, decimal valorCalculado, int estilo) =>
            new(MainNs + "c",
                new XAttribute("r", referencia),
                new XAttribute("s", estilo),
                new XElement(MainNs + "f", formula),
                new XElement(MainNs + "v", valorCalculado.ToString("0.00", CultureInfo.InvariantCulture)));

        private static string SanitizarXml(string texto) =>
            new(texto.Where(c => c == '\t' || c == '\n' || c == '\r' || c >= 0x20).ToArray());

        private static void EscreverXml(ZipArchive zip, string caminho, XDocument doc)
        {
            var entry = zip.CreateEntry(caminho, CompressionLevel.Optimal);
            using var entryStream = entry.Open();
            using var writer = new StreamWriter(entryStream, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
            doc.Save(writer, SaveOptions.DisableFormatting);
        }
    }
}
