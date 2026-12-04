using System.Net;
using System.Net.Mail;
using System.Net.Mime;
using System.Text;
using System.Text.Json;

using CMS.EmailEngine;

using Microsoft.Extensions.Options;
using Microsoft.Graph;
using Microsoft.Kiota.Abstractions.Authentication;

using XperienceCommunity.MicrosoftExchange.OAuthEmailClient;

namespace XperienceCommunity.MicrosoftExchange.Tests;

[TestFixture]
public class ExchangeOAuthEmailClientTests
{
    private const string Sender = "sender@example.com";

    private CapturingHandler handler = null!;
    private ExchangeOAuthEmailClient client = null!;

    [SetUp]
    public void SetUp()
    {
        handler = new CapturingHandler();
        var graphClient = new GraphServiceClient(new HttpClient(handler), new AnonymousAuthenticationProvider());
        var options = Options.Create(new MicrosoftGraphApiSettings
        {
            TenantId = "tenant",
            ClientId = "client",
            ClientSecret = "secret",
            EmailFrom = Sender,
        });
        client = new ExchangeOAuthEmailClient(graphClient, options);
    }

    [TearDown]
    public void TearDown() => handler.Dispose();

    [Test]
    public async Task SendEmail_WithoutAttachments_SendsMessageWithoutAttachments()
    {
        using var email = CreateEmail();

        var result = await client.SendEmail(email);

        Assert.That(result.Success, Is.True);
        Assert.That(Uri.UnescapeDataString(handler.RequestUri!.AbsolutePath), Does.EndWith($"/users/{Sender}/sendMail"));
        var message = handler.Body!.RootElement.GetProperty("Message");
        Assert.That(message.GetProperty("subject").GetString(), Is.EqualTo("Subject"));
        Assert.That(message.TryGetProperty("attachments", out _), Is.False);
    }

    [Test]
    public async Task SendEmail_WithAttachment_SendsFileAttachment()
    {
        byte[] content = Encoding.UTF8.GetBytes("report content");
        using var email = CreateEmail();
        email.Attachments.Add(new Attachment(new MemoryStream(content), "report.txt", MediaTypeNames.Text.Plain));

        var result = await client.SendEmail(email);

        Assert.That(result.Success, Is.True);
        var attachments = handler.Body!.RootElement.GetProperty("Message").GetProperty("attachments");
        Assert.That(attachments.GetArrayLength(), Is.EqualTo(1));
        var attachment = attachments[0];
        Assert.Multiple(() =>
        {
            Assert.That(attachment.GetProperty("@odata.type").GetString(), Is.EqualTo("#microsoft.graph.fileAttachment"));
            Assert.That(attachment.GetProperty("name").GetString(), Is.EqualTo("report.txt"));
            Assert.That(attachment.GetProperty("contentType").GetString(), Is.EqualTo("text/plain"));
            Assert.That(attachment.GetProperty("contentBytes").GetString(), Is.EqualTo(Convert.ToBase64String(content)));
            Assert.That(attachment.GetProperty("isInline").GetBoolean(), Is.False);
            Assert.That(attachment.TryGetProperty("contentId", out _), Is.False);
        });
    }

    [Test]
    public async Task SendEmail_WithInlineAttachment_KeepsContentIdForCidReferences()
    {
        byte[] content = [0x89, 0x50, 0x4E, 0x47];
        using var email = CreateEmail();
        var image = new Attachment(new MemoryStream(content), "logo.png", MediaTypeNames.Image.Png)
        {
            ContentId = "logo",
        };
        image.ContentDisposition!.Inline = true;
        email.Attachments.Add(image);

        await client.SendEmail(email);

        var attachment = handler.Body!.RootElement.GetProperty("Message").GetProperty("attachments")[0];
        Assert.Multiple(() =>
        {
            Assert.That(attachment.GetProperty("name").GetString(), Is.EqualTo("logo.png"));
            Assert.That(attachment.GetProperty("contentId").GetString(), Is.EqualTo("logo"));
            Assert.That(attachment.GetProperty("isInline").GetBoolean(), Is.True);
            Assert.That(attachment.GetProperty("contentBytes").GetString(), Is.EqualTo(Convert.ToBase64String(content)));
        });
    }

    [Test]
    public async Task SendEmail_WithMultipleAttachments_SendsAllInOrder()
    {
        using var email = CreateEmail();
        email.Attachments.Add(new Attachment(new MemoryStream([1]), "a.bin", MediaTypeNames.Application.Octet));
        email.Attachments.Add(new Attachment(new MemoryStream([2]), "b.bin", MediaTypeNames.Application.Octet));

        await client.SendEmail(email);

        var attachments = handler.Body!.RootElement.GetProperty("Message").GetProperty("attachments");
        Assert.That(attachments.EnumerateArray().Select(a => a.GetProperty("name").GetString()), Is.EqualTo(new[] { "a.bin", "b.bin" }));
    }

    [Test]
    public async Task SendEmail_AttachmentStreamAlreadyRead_SendsFullContent()
    {
        byte[] content = Encoding.UTF8.GetBytes("full content");
        var stream = new MemoryStream(content);
        stream.Seek(0, SeekOrigin.End);
        using var email = CreateEmail();
        email.Attachments.Add(new Attachment(stream, "full.txt", MediaTypeNames.Text.Plain));

        await client.SendEmail(email);

        var attachment = handler.Body!.RootElement.GetProperty("Message").GetProperty("attachments")[0];
        Assert.That(attachment.GetProperty("contentBytes").GetString(), Is.EqualTo(Convert.ToBase64String(content)));
    }

    [Test]
    public async Task SendEmail_SubclassReplacingAttachments_SendsOnlySubclassAttachments()
    {
        using var email = CreateEmail();
        email.Attachments.Add(new Attachment(new MemoryStream([1]), "original.bin", MediaTypeNames.Application.Octet));
        var subclassClient = new ReplacingAttachmentsClient(new GraphServiceClient(new HttpClient(handler), new AnonymousAuthenticationProvider()));

        await subclassClient.SendEmail(email);

        var attachments = handler.Body!.RootElement.GetProperty("Message").GetProperty("attachments");
        Assert.That(attachments.EnumerateArray().Select(a => a.GetProperty("name").GetString()), Is.EqualTo(new[] { "custom.bin" }));
    }

    private static EmailMessage CreateEmail() => new()
    {
        From = Sender,
        Recipients = "recipient@example.com",
        Subject = "Subject",
        Body = "<p>Body</p>",
        EmailFormat = EmailFormatEnum.Html,
    };

    private sealed class ReplacingAttachmentsClient(GraphServiceClient graphClient)
        : ExchangeOAuthEmailClient(graphClient, Options.Create(new MicrosoftGraphApiSettings
        {
            TenantId = "tenant",
            ClientId = "client",
            ClientSecret = "secret",
            EmailFrom = Sender,
        }))
    {
        protected override Microsoft.Graph.Models.Message ConvertToMessage(EmailMessage emailMessage)
        {
            var message = base.ConvertToMessage(emailMessage);
            message.Attachments = [new Microsoft.Graph.Models.FileAttachment { OdataType = "#microsoft.graph.fileAttachment", Name = "custom.bin", ContentBytes = [9] }];
            return message;
        }
    }

    private sealed class CapturingHandler : HttpMessageHandler
    {
        public Uri? RequestUri { get; private set; }

        public JsonDocument? Body { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            RequestUri = request.RequestUri;
            Body = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(cancellationToken));
            return new HttpResponseMessage(HttpStatusCode.Accepted);
        }

        protected override void Dispose(bool disposing)
        {
            Body?.Dispose();
            base.Dispose(disposing);
        }
    }
}
