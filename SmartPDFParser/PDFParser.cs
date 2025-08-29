using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using UglyToad.PdfPig;

namespace SmartPDFParser;
public class PdfExtractor
{
    public class FieldPair
    {
        public string Label { get; set; }
        public string Value { get; set; }
    }

    public static async Task<List<FieldPair>> ExtractFields(
        string pdfPath,
        int pageNumber = 1,
        string model = "llama3.2:3b")
    {
        string pdfText = ExtractPdfText(pdfPath, pageNumber);
        return await ProcessWithOllama(pdfText, model);
    }

    private static string ExtractPdfText(string filePath, int pageNumber)
    {
        using var document = PdfDocument.Open(filePath);
        var page = document.GetPage(pageNumber);

        // Simple and memory-efficient extraction
        return string.Join("\n", page.GetWords()
            .GroupBy(w => (int)w.BoundingBox.Bottom)
            .OrderByDescending(g => g.Key)
            .Select(g => string.Join(" ", g.OrderBy(w => w.BoundingBox.Left).Select(w => w.Text))));
    }

    private static async Task<List<FieldPair>> ProcessWithOllama(string text, string model)
    {
        using var httpClient = new HttpClient();
        httpClient.Timeout = TimeSpan.FromMinutes(10);

        var prompt = $@"
EXTRACT LABEL-VALUE PAIRS FROM THIS DOCUMENT:
{text}

Rules:
1. Every object must have exactly two properties: ""Label"" and ""Value"".
2. Wrap the output in a single JSON object under the key ""response"".
3. Do NOT return anything outside the JSON.
5. This is US IRS form, so the labels will be specific to that form.
6. Extract the most relevant fields, such as:
   - Name
   - EIN/SSN
   - Tax Year
   - Engagement Type like 1065, 1040, 1120S, etc.
   - Address
   - Other financial data like refund

Only output:
{{
  ""response"": [
    {{ ""Label"": ""Name"", ""Value"": ""John Doe"" }},
    ...
  ]
}}";

        var request = new
        {
            model,
            prompt,
            format = "json", // Ensure output is structured JSON only
            stream = true    // <-- Required for /generate
        };

        var response = await httpClient.PostAsJsonAsync(
            "http://localhost:11434/api/generate",
            request);

        if (!response.IsSuccessStatusCode)
            return new List<FieldPair>();

        // Read response stream and accumulate "response" field parts
        using var stream = await response.Content.ReadAsStreamAsync();
        using var reader = new StreamReader(stream);
        var builder = new StringBuilder();

        while (!reader.EndOfStream)
        {
            var line = await reader.ReadLineAsync();
            if (string.IsNullOrWhiteSpace(line)) continue;

            using var doc = JsonDocument.Parse(line);
            if (doc.RootElement.TryGetProperty("response", out var part))
            {
                builder.Append(part.GetString());
            }
        }

        // Final JSON string (should look like: { "response": [ ... ] })
        var fullJson = builder.ToString();

        try
        {
            using var jsonDoc = JsonDocument.Parse(fullJson);
            var items = jsonDoc.RootElement
                .GetProperty("response")
                .Deserialize<List<FieldPair>>();

            return items ?? new List<FieldPair>();
        }
        catch
        {
            return new List<FieldPair>();
        }
    }
}