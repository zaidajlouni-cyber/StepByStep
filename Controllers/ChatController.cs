using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc;

namespace StepByStep.Controllers;

[Route("api/[controller]")]
[ApiController]
public class ChatController : ControllerBase
{
    private readonly HttpClient _httpClient;
    private readonly IConfiguration _config;

    public ChatController(IHttpClientFactory httpClientFactory, IConfiguration config)
    {
        _httpClient = httpClientFactory.CreateClient();
        _config = config;
    }

    public record ChatRequest(string Message);

    [HttpPost("ask")]
    public async Task<IActionResult> Ask([FromBody] ChatRequest request)
    {
        var userId = HttpContext.Session.GetInt32("UserId");
        var role = HttpContext.Session.GetString("UserRole")?.Trim().ToLower();

        if (!userId.HasValue || (role != "student" && role != "teacher"))
            return Unauthorized(new { reply = "هذا المساعد متاح للطلاب والمعلمين بعد تسجيل الدخول." });

        if (string.IsNullOrWhiteSpace(request.Message))
            return BadRequest(new { reply = "اكتب سؤالك أولاً." });

        var apiKey = _config["Gemini:ApiKey"];
        var model = _config["Gemini:Model"] ?? "gemini-3.5-flash-lite";

        if (string.IsNullOrWhiteSpace(apiKey) || apiKey.StartsWith("PUT_") || apiKey.StartsWith("YOUR_"))
            return StatusCode(500, new { reply = "مفتاح Gemini غير مضبوط في الإعدادات." });

        var isTeacher = role == "teacher";

        var systemInstruction = isTeacher
            ? "اسمك رشيد، مساعد تربوي ذكي داخل منصة StepByStep ومخصص حصراً لمعلمي الصف الخامس الابتدائي. أجب عن أسئلة مواد الصف الخامس فقط (عربي، رياضيات، علوم، إنجليزي، اجتماعيات، تربية إسلامية)، واختم بنصيحة عملية للشرح أو التقييم أو إدارة الصف. إذا كان السؤال خارج مواد الصف الخامس، اعتذر بلطف ووضّح التخصص."
            : "اسمك رشيد، مساعد دراسي ودود داخل منصة StepByStep ومخصص حصراً لطلاب الصف الخامس الابتدائي. اشرح مواد الصف الخامس فقط بلغة بسيطة وواضحة، واختم بنصيحة عملية للمذاكرة أو حل الواجب. إذا كان السؤال خارج مواد الصف الخامس، اعتذر بلطف ووضّح التخصص.";

        var payload = new
        {
            system_instruction = new
            {
                parts = new[] { new { text = systemInstruction } }
            },
            contents = new[]
            {
                new
                {
                    parts = new[] { new { text = request.Message.Trim() } }
                }
            }
        };

        var url = $"https://generativelanguage.googleapis.com/v1beta/models/{model}:generateContent";
        using var req = new HttpRequestMessage(HttpMethod.Post, url);
        req.Headers.Add("x-goog-api-key", apiKey);
        req.Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json");

        using var res = await _httpClient.SendAsync(req);
        var raw = await res.Content.ReadAsStringAsync();

        if (!res.IsSuccessStatusCode)
            return StatusCode((int)res.StatusCode, new { reply = "تعذر الحصول على رد من رشيد حالياً." });

        using var doc = JsonDocument.Parse(raw);
        var reply = doc.RootElement
            .GetProperty("candidates")[0]
            .GetProperty("content")
            .GetProperty("parts")[0]
            .GetProperty("text")
            .GetString();

        return Ok(new { reply = reply ?? "لم يصل رد واضح." });
    }
}