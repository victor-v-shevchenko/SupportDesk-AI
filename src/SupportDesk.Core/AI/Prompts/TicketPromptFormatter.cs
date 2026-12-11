using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using SupportDesk.Core.Tickets;

namespace SupportDesk.Core.AI.Prompts;

/// <summary>
/// Puts a ticket into a prompt as customer data (PLAN.md 6.3): inside <c>&lt;ticket&gt;…&lt;/ticket&gt;</c>, with every field
/// escaped so nothing the customer wrote can close the tag or open a new one.
/// </summary>
public static partial class TicketPromptFormatter
{
    // A new field the customer types freely must also go into FreeText, which the injection guard reads
    public static string Format(Ticket ticket)
    {
        ArgumentNullException.ThrowIfNull(ticket);

        var text = new StringBuilder();
        text.Append("<ticket>\n");
        text.Append(CultureInfo.InvariantCulture, $"Ticket number: {Escape(ticket.Number)}\n");
        text.Append(CultureInfo.InvariantCulture, $"Customer: {Escape(ticket.CustomerName)}\n");
        // Said even when there is none: with the line left out, a model gave the ticket number as the order number
        text.Append(CultureInfo.InvariantCulture, $"Order number: {Escape(ticket.OrderNumber ?? "none")}\n");
        text.Append(CultureInfo.InvariantCulture, $"Subject: {Escape(ticket.Subject)}\n");
        text.Append(CultureInfo.InvariantCulture, $"Body:\n{Escape(ticket.Body)}\n");
        text.Append("</ticket>");
        return text.ToString();
    }

    /// <summary>
    /// The fields <see cref="Format"/> writes that the customer types freely: the name, the subject and the body. The number is
    /// ours and the order number is checked against its pattern when the ticket is created. The injection guard reads these.
    /// </summary>
    public static IReadOnlyList<string> FreeText(Ticket ticket)
    {
        ArgumentNullException.ThrowIfNull(ticket);

        return [ticket.CustomerName, ticket.Subject, ticket.Body];
    }

    /// <summary>
    /// Replaces the <c>&lt;</c> of anything that reads as a <c>ticket</c> tag (<c>&lt;/ticket&gt;</c>, <c>&lt;/TICKET &gt;</c>,
    /// <c>&lt; /ticket</c>, <c>&lt;ticket&gt;</c>) with <c>&amp;lt;</c>, and the same for <c>tool_result</c> and <c>sources</c>,
    /// so the customer can't fake a tool result or an article the reply prompt says to trust. The rest of the text is
    /// left as the customer wrote it.
    /// </summary>
    public static string Escape(string text)
    {
        ArgumentNullException.ThrowIfNull(text);

        return TicketTagRegex().Replace(text, "&lt;");
    }

    [GeneratedRegex(@"<(?=\s*/?\s*(?:ticket|sources|tool_result))", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex TicketTagRegex();
}
