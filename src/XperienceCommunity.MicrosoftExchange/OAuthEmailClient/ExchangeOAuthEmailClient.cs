using CMS.EmailEngine;

using Microsoft.Extensions.Options;
using Microsoft.Graph;
using Microsoft.Graph.Models;
using Microsoft.Graph.Users.Item.SendMail;

using XperienceCommunity.MicrosoftExchange.Helpers;

namespace XperienceCommunity.MicrosoftExchange.OAuthEmailClient;

public class ExchangeOAuthEmailClient : IEmailClient
{
    protected readonly GraphServiceClient MicrosoftGraphClient;
    protected readonly string EmailAddress;

    public ExchangeOAuthEmailClient(GraphServiceClient graphClient, IOptions<MicrosoftGraphApiSettings> microsoftGraphOptions)
    {
        EmailAddress = microsoftGraphOptions.Value.EmailFrom;
        MicrosoftGraphClient = graphClient;
    }

    public virtual async Task<EmailSendResult> SendEmail(EmailMessage emailMessage, CancellationToken cancellationToken = default)
    {
        var requestBody = new SendMailPostRequestBody
        {
            Message = ConvertToMessage(emailMessage),
        };

        try
        {
            await MicrosoftGraphClient.Users[EmailAddress].SendMail.PostAsync(requestBody, cancellationToken: cancellationToken);
        }
        catch (Exception ex)
        {
            return new EmailSendResult(false, ex.Message);
        }
        return new EmailSendResult(true);
    }

    protected virtual Message ConvertToMessage(EmailMessage emailMessage)
    {
        var message = new Message
        {
            Subject = emailMessage.Subject,
            Body = new ItemBody
            {
                ContentType = emailMessage.EmailFormat == EmailFormatEnum.PlainText ? BodyType.Text : BodyType.Html,
                Content = emailMessage.Body,
            },
            ToRecipients = [.. RecipientsEmailHelper.GetRecipients(emailMessage.Recipients)],
            CcRecipients = [.. RecipientsEmailHelper.GetRecipients(emailMessage.CcRecipients)],
            BccRecipients = [.. RecipientsEmailHelper.GetRecipients(emailMessage.BccRecipients)],
            ReplyTo = [.. RecipientsEmailHelper.GetRecipients(emailMessage.ReplyTo)],
        };

        if (emailMessage.Attachments.Count > 0)
        {
            message.Attachments = [.. emailMessage.Attachments.Select(ConvertToAttachment)];
        }

        return message;
    }

    protected virtual Attachment ConvertToAttachment(System.Net.Mail.Attachment attachment)
    {
        var contentStream = attachment.ContentStream;
        if (contentStream.CanSeek)
        {
            contentStream.Position = 0;
        }

        using var content = new MemoryStream();
        contentStream.CopyTo(content);

        var fileAttachment = new FileAttachment
        {
            OdataType = "#microsoft.graph.fileAttachment",
            Name = attachment.Name,
            ContentType = attachment.ContentType.MediaType,
            ContentBytes = content.ToArray(),
            IsInline = attachment.ContentDisposition?.Inline ?? false,
        };

        // Only inline parts are referenced by cid; the ContentId getter invents a random id when none was set.
        if (fileAttachment.IsInline == true)
        {
            fileAttachment.ContentId = attachment.ContentId;
        }

        return fileAttachment;
    }
}
