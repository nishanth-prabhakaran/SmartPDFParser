// See https://aka.ms/new-console-template for more information
using SmartPDFParser;


var fields = await PdfExtractor.ExtractFields("D:\\My Projects\\Github\\SmartPDFParser\\SmartPDFParser\\SmartPDFParser\\PDFData\\f1065.pdf");

Console.WriteLine("Structured Field Extraction Results:");
foreach (var field in fields)
{
    Console.WriteLine($"- {field.Label}: {field.Value}");
}