using System.Text.Json;
using Vindioo.Models;

namespace Vindioo.Services;

/// <summary>
/// Oordelen vanuit Telegram: onder elk gemeld koopje staan twee knoppen, en een antwoord op dat bericht is je reden.
///
/// <para>Vindioo heeft geen server, dus het vraagt zelf aan Telegram of er iets gebeurde, bij elke tik van de planner. Telegram
/// houdt dat hoogstens 24 uur vast: staat Vindioo langer uit, dan is een druk op de knop verloren.</para>
/// </summary>
public static class TelegramVerdicts
{
    public const string Good = "goed", Bad = "slecht";

    /// <summary>De knoppen onder een bericht. Het gekozen oordeel krijgt een vinkje.</summary>
    public static object Buttons(BargainVerdict chosen = BargainVerdict.None) => new
    {
        inline_keyboard = new[]
        {
            new[]
            {
                new { text = (chosen == BargainVerdict.Good ? "✅ " : "") + "Koopje", callback_data = Good },
                new { text = (chosen == BargainVerdict.Bad ? "✅ " : "") + "Geen koopje", callback_data = Bad }
            }
        }
    };

    private static long _offset;
    private static bool _bezig;
    private static string _vorigeFout = "";

    /// <summary>Er kwam een oordeel of een reden binnen: het tabblad Koopjes mag verversen.</summary>
    public static event Action? Changed;

    /// <summary>
    /// Haalt op wat je sinds de vorige keer aantikte of antwoordde. Enkel als er een bericht met knoppen verstuurd is, en enkel
    /// uit jouw eigen chat: een bot is voor iedereen te vinden.
    /// </summary>
    public static async Task TickAsync(HistoryStore history, IReadOnlyList<SiteDefinition> sites, CancellationToken ct = default)
    {
        var settings = AppSettings.Current.Notify;
        if (_bezig || !settings.Telegram || settings.TelegramToken.Length == 0 || settings.TelegramChatId.Length == 0) return;

        _bezig = true;
        try
        {
            if (!history.HasTelegramMessages()) return;

            var antwoord = await Notifier.TelegramAanroepAsync(settings, "getUpdates",
                new { offset = _offset, timeout = 0, allowed_updates = new[] { "callback_query", "message" } }, ct);
            _vorigeFout = "";

            foreach (var update in antwoord.EnumerateArray())
            {
                // Eerst verder tellen: een bericht waar Vindioo over struikelt, mag niet elke tik terugkomen.
                _offset = update.GetProperty("update_id").GetInt64() + 1;
                try
                {
                    await HandleAsync(update, settings, history, sites, ct);
                }
                catch (Exception ex) when (!ct.IsCancellationRequested)
                {
                    Log.Write($"Telegram: een oordeel verwerken mislukte - {ex.Message}");
                }
            }
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            // Elke halve minuut dezelfde regel zou het logboek vullen.
            if (ex.Message != _vorigeFout) Log.Write($"Telegram: je oordelen ophalen mislukte - {ex.Message}");
            _vorigeFout = ex.Message;
        }
        finally
        {
            _bezig = false;
        }
    }

    private static async Task HandleAsync(JsonElement update, NotifySettings settings, HistoryStore history,
        IReadOnlyList<SiteDefinition> sites, CancellationToken ct)
    {
        if (update.TryGetProperty("callback_query", out var druk))
        {
            var id = druk.GetProperty("id").GetString();
            if (!druk.TryGetProperty("message", out var onder) || !IsMine(onder, settings)) return;

            var bericht = onder.GetProperty("message_id").GetInt64();
            var gekozen = druk.TryGetProperty("data", out var data) ? data.GetString() : "";
            if (gekozen is not (Good or Bad) || Find(bericht, history) is not { } record)
            {
                await Notifier.TelegramAanroepAsync(settings, "answerCallbackQuery", new { callback_query_id = id, text = "Dit zoekertje ken ik niet meer." }, ct);
                return;
            }

            var oordeel = gekozen == Good ? BargainVerdict.Good : BargainVerdict.Bad;
            var nieuw = record.Verdict != oordeel;
            if (nieuw) BargainLessons.Judge(record, oordeel, history);
            Log.Write($"Telegram: '{record.Listing.Title.Trim()}' aangeduid als {(oordeel == BargainVerdict.Good ? "koopje" : "geen koopje")}");
            Changed?.Invoke();

            await Notifier.TelegramAanroepAsync(settings, "answerCallbackQuery", new
            {
                callback_query_id = id,
                text = oordeel == BargainVerdict.Good ? "Aangeduid als koopje." : "Geen koopje. Antwoord op dit bericht met de reden, dan leert Vindioo ervan."
            }, ct);

            // Telegram weigert een wijziging die niets wijzigt.
            if (nieuw)
                await Notifier.TelegramAanroepAsync(settings, "editMessageReplyMarkup",
                    new { chat_id = settings.TelegramChatId, message_id = bericht, reply_markup = Buttons(oordeel) }, ct);
            return;
        }

        if (!update.TryGetProperty("message", out var tekstBericht) || !IsMine(tekstBericht, settings) ||
            !tekstBericht.TryGetProperty("reply_to_message", out var op) ||
            !tekstBericht.TryGetProperty("text", out var tekst) || tekst.GetString()?.Trim() is not { Length: > 0 } reden ||
            Find(op.GetProperty("message_id").GetInt64(), history) is not { } gemeld) return;

        if (!gemeld.IsJudged)
        {
            await Answer("Druk eerst op Koopje of Geen koopje.");
            return;
        }

        gemeld.SavedReason = reden.Length > 300 ? reden[..300] : reden;
        gemeld.Reason = gemeld.SavedReason;
        gemeld.IsPending = gemeld.IsBad;
        gemeld.Reply = "Je reden is bewaard.";
        history.SaveVerdict(gemeld);
        if (gemeld.IsBad) await BargainLessons.LearnAsync(gemeld, history, sites, ct);
        Changed?.Invoke();
        await Answer(gemeld.Reply);

        Task Answer(string text) => Notifier.TelegramAanroepAsync(settings, "sendMessage",
            new { chat_id = settings.TelegramChatId, text }, ct);
    }

    private static bool IsMine(JsonElement bericht, NotifySettings settings) =>
        bericht.TryGetProperty("chat", out var chat) && chat.TryGetProperty("id", out var id) && id.GetRawText() == settings.TelegramChatId.Trim();

    private static BargainRecord? Find(long messageId, HistoryStore history) =>
        history.GetTelegramKey(messageId) is { } key ? history.GetBargainLog().FirstOrDefault(r => r.Listing.Key == key) : null;
}
