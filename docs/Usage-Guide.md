# Usage Guide

This guide provides instructions for extending the `ExchangeOAuthEmailClient` class to customize email sending behavior.

## Extending ExchangeOAuthEmailClient

The `ExchangeOAuthEmailClient` class is designed to be extended for custom scenarios. It provides `virtual` methods that can be overridden to customize behavior.

### Common Extension Scenarios

The base `ExchangeOAuthEmailClient` class can be extended to add custom functionality:

- **Attachment handling** - Change how attachments are converted (see below)
- **Custom headers** - Add tracking headers, priority levels, or custom metadata
- **Reply-to customization** - Implement dynamic reply-to addresses based on content
- **Logging and monitoring** - Add telemetry or logging around email operations
- **Error handling** - Implement custom retry logic or error notification

### Customizing Attachments

`EmailMessage.Attachments` are converted to Graph file attachments by the `virtual` `ConvertToAttachment` method. Inline attachments (`ContentDisposition.Inline`) keep their `ContentId`, so `cid:` references in the HTML body keep working. Override `ConvertToAttachment` to change how a single attachment is mapped:

```csharp
using Microsoft.Extensions.Options;
using Microsoft.Graph;
using Microsoft.Graph.Models;
using XperienceCommunity.MicrosoftExchange.OAuthEmailClient;

namespace YourProject.Email;

public class CustomAttachmentEmailClient : ExchangeOAuthEmailClient
{
    public CustomAttachmentEmailClient(GraphServiceClient graphClient, IOptions<MicrosoftGraphApiSettings> options)
        : base(graphClient, options)
    {
    }

    protected override Attachment ConvertToAttachment(System.Net.Mail.Attachment attachment)
    {
        var graphAttachment = base.ConvertToAttachment(attachment);
        graphAttachment.Name = $"Report - {graphAttachment.Name}";
        return graphAttachment;
    }
}
```

### Overriding Send Behavior

For advanced scenarios, you can override the `SendEmail` method to add custom logic.

### Registering Custom Implementation

After creating your custom email client, register it in `Program.cs`:

#### Replace the default registration

Instead of using `AddMicrosoftExchangeEmailSender`, manually register your custom implementation:


## Using a custom configuration section

You can specify a different configuration section key name instead of the default `"MicrosoftGraphApiEmailSender"`:

```csharp
builder.Services.AddMicrosoftExchangeEmailSender(builder.Configuration, "MyCustomSection");
```
