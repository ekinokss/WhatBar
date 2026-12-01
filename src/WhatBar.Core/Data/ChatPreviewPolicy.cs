using WhatBar.Core.Models;
using WhatBar.Core.Settings;

namespace WhatBar.Core.Data;

/// <summary>
/// S-035 preview formatting. The sender prefix is used only when the source
/// supplied an authorized push name for a group's latest incoming message;
/// no phone number or chat id is ever substituted.
/// </summary>
public static class ChatPreviewPolicy
{
    public static string Format(ChatSummary chat, WhatBarSettings settings)
    {
        if (!settings.ShowMessagePreviews || string.IsNullOrWhiteSpace(chat.Preview))
        {
            return string.Empty;
        }

        if (chat.Group
            && settings.ShowGroupMessageSender
            && !string.IsNullOrWhiteSpace(chat.SenderName))
        {
            return $"{chat.SenderName}: {chat.Preview}";
        }

        return chat.Preview;
    }
}
