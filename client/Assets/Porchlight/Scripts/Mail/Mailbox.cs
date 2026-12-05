using System;
using System.Collections.Generic;
using System.Linq;
using Porchlight.Client.Networking;
using Porchlight.Protocol;
using UnityEngine;

namespace Porchlight.Client.Mail
{
    /// <summary>
    /// The signed-in player's mailbox as the server last reported it. It
    /// holds no rules: sending, opening, taking items and throwing letters
    /// away are intents sent to the server.
    /// </summary>
    public sealed class Mailbox : MonoBehaviour
    {
        NeighborhoodClient client;
        readonly Dictionary<long, Letter> letters = new Dictionary<long, Letter>();
        bool inUse;      // the mail window is open
        bool? reported;  // what the server was last told; null since (re)connecting

        /// <summary>Raised whenever the mailbox changes.</summary>
        public event Action Changed;

        /// <summary>Raised for each letter that has just been delivered.</summary>
        public event Action<Letter> Arrived;

        /// <summary>Letters in the mailbox, newest first.</summary>
        public IEnumerable<Letter> Letters => letters.Values.OrderByDescending(l => l.Id);

        public int UnreadCount => letters.Values.Count(l => !l.Read);

        public void Bind(NeighborhoodClient neighborhoodClient)
        {
            client = neighborhoodClient;
            client.WelcomeReceived += OnWelcome;
            client.MailUpdated += OnMail;
        }

        void OnDestroy()
        {
            if (client == null) return;
            client.WelcomeReceived -= OnWelcome;
            client.MailUpdated -= OnMail;
        }

        void OnWelcome(Welcome welcome)
        {
            letters.Clear();
            foreach (var l in welcome.Mail) letters[l.Id] = l;
            Changed?.Invoke();
            reported = null; // a new session starts with the mail closed
            if (inUse) ReportInUse();
        }

        void OnMail(MailUpdate update)
        {
            foreach (var l in update.Letters) letters[l.Id] = l;
            foreach (var id in update.RemovedLetterIds) letters.Remove(id);
            if (update.Arrived)
                foreach (var l in update.Letters) Arrived?.Invoke(l);
            Changed?.Invoke();
        }

        public Letter Letter(long id) => letters.TryGetValue(id, out var l) ? l : null;

        // ---- Intents ----

        public void Send(int toHouseNumber, string body, IEnumerable<MailAttachment> items)
        {
            var m = new SendMail { ToHouseNumber = toHouseNumber, Body = body ?? "" };
            m.Items.AddRange(items);
            client.Send(new ClientMessage { SendMail = m });
        }

        public void Open(long letterId)
        {
            var l = Letter(letterId);
            if (l == null || l.Read) return;
            client.Send(new ClientMessage { OpenLetter = new OpenLetter { LetterId = letterId } });
        }

        public void TakeItems(long letterId) =>
            client.Send(new ClientMessage { TakeLetterItems = new TakeLetterItems { LetterId = letterId } });

        public void Delete(long letterId) =>
            client.Send(new ClientMessage { DeleteLetter = new DeleteLetter { LetterId = letterId } });

        /// <summary>
        /// Says whether the mail window is open. The server opens the
        /// mailbox's door for everyone while it is and the player is at the
        /// mailbox. Safe to call every frame; only changes are sent.
        /// </summary>
        public void SetInUse(bool open)
        {
            inUse = open;
            if (reported != open && (reported != null || open)) ReportInUse();
        }

        void ReportInUse()
        {
            reported = inUse;
            client.Send(new ClientMessage { UseMailbox = new UseMailbox { Open = inUse } });
        }
    }
}
