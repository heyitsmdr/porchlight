using System;
using System.Collections.Generic;
using System.Linq;
using Porchlight.Client.Networking;
using Porchlight.Protocol;
using UnityEngine;

namespace Porchlight.Client.Economy
{
    /// <summary>
    /// The signed-in player's items, containers, wallet and journal, as the
    /// server last reported them, plus the shops and the player's door. It
    /// holds no rules: every change is an intent sent to the server.
    /// </summary>
    public sealed class Holdings : MonoBehaviour
    {
        public const int JournalPage = 50;

        NeighborhoodClient client;
        readonly Dictionary<string, ItemType> types = new Dictionary<string, ItemType>();
        readonly Dictionary<long, Item> items = new Dictionary<long, Item>();
        readonly List<Container> containers = new List<Container>();
        readonly List<Shop> shops = new List<Shop>();
        readonly List<WalletEntry> journal = new List<WalletEntry>();

        /// <summary>Raised whenever items, the wallet or the journal change.</summary>
        public event Action Changed;

        public Wallet Wallet { get; private set; }
        public IReadOnlyList<Container> Containers => containers;
        public IReadOnlyList<Shop> Shops => shops;
        /// <summary>Journal entries loaded so far, newest first.</summary>
        public IReadOnlyList<WalletEntry> Journal => journal;
        public bool JournalHasMore { get; private set; } = true;
        public bool JournalLoading { get; private set; }

        /// <summary>The player's front door, where house storage can be used.</summary>
        public Vector3 Door { get; private set; }
        public float StorageReach { get; private set; }

        public void Bind(NeighborhoodClient neighborhoodClient)
        {
            client = neighborhoodClient;
            client.WelcomeReceived += OnWelcome;
            client.InventoryUpdated += OnInventory;
            client.WalletUpdated += OnWallet;
            client.WalletJournalReceived += OnJournal;
        }

        void OnDestroy()
        {
            if (client == null) return;
            client.WelcomeReceived -= OnWelcome;
            client.InventoryUpdated -= OnInventory;
            client.WalletUpdated -= OnWallet;
            client.WalletJournalReceived -= OnJournal;
        }

        void OnWelcome(Welcome welcome)
        {
            types.Clear();
            foreach (var t in welcome.ItemTypes) types[t.Id] = t;
            containers.Clear();
            containers.AddRange(welcome.Containers);
            items.Clear();
            foreach (var it in welcome.Items) items[it.Id] = it;
            shops.Clear();
            shops.AddRange(welcome.Shops);
            Wallet = welcome.Wallet;
            journal.Clear();
            JournalHasMore = true;
            JournalLoading = false;
            var home = welcome.Plots[welcome.HomePlotId - 1];
            Door = new Vector3(home.DoorX, 0f, home.DoorZ);
            StorageReach = home.StorageReach;
            Changed?.Invoke();
        }

        void OnInventory(InventoryUpdate update)
        {
            foreach (var it in update.Items) items[it.Id] = it;
            foreach (var id in update.RemovedItemIds) items.Remove(id);
            Changed?.Invoke();
        }

        void OnWallet(WalletUpdate update)
        {
            Wallet = update.Wallet;
            // New entries go on top of whatever history is loaded. If none is
            // loaded yet, the wallet window loads the newest page when opened.
            if (update.Entry != null && journal.Count > 0 && update.Entry.Id > journal[0].Id)
                journal.Insert(0, update.Entry);
            Changed?.Invoke();
        }

        void OnJournal(WalletJournal page)
        {
            JournalLoading = false;
            if (page.BeforeId == 0) journal.Clear();
            var oldest = journal.Count > 0 ? journal[journal.Count - 1].Id : long.MaxValue;
            journal.AddRange(page.Entries.Where(e => e.Id < oldest));
            JournalHasMore = page.More;
            Changed?.Invoke();
        }

        // ---- Queries ----

        public ItemType Type(string id) =>
            types.TryGetValue(id, out var t) ? t : new ItemType { Id = id, Name = id };

        public Container OfKind(ContainerKind kind) => containers.FirstOrDefault(c => c.Kind == kind);

        public Item Item(long id) => items.TryGetValue(id, out var it) ? it : null;

        public IEnumerable<Item> In(Container c) =>
            items.Values.Where(it => it.ContainerId == c.Id).OrderBy(it => it.Id);

        public long Used(Container c) => In(c).Sum(it => Type(it.TypeId).VolumeMl * it.Quantity);

        public long Count(ContainerKind kind, string typeId)
        {
            var c = OfKind(kind);
            return c == null ? 0 : In(c).Where(it => it.TypeId == typeId).Sum(it => it.Quantity);
        }

        /// <summary>Whether the player standing at <paramref name="position"/> can use the container.</summary>
        public bool CanReach(Container c, Vector3 position) =>
            c.Kind != ContainerKind.HouseStorage || AtDoor(position);

        /// <summary>Whether <paramref name="position"/> is at the player's front door, by the storage and mailbox.</summary>
        public bool AtDoor(Vector3 position) => Flat(position - Door).magnitude <= StorageReach;

        /// <summary>The shop the player is standing at, or null.</summary>
        public Shop ShopAt(Vector3 position) =>
            shops.FirstOrDefault(s => Flat(position - new Vector3(s.X, 0f, s.Z)).magnitude <= s.Reach);

        static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0f, v.z);

        public static string Litres(long ml) => (ml / 1000f).ToString(ml % 1000 == 0 ? "0" : "0.##") + " L";

        // ---- Intents ----

        public void Move(long itemId, long quantity, long toContainerId, long intoItemId = 0) =>
            client.Send(new ClientMessage
            {
                MoveItem = new MoveItem { ItemId = itemId, Quantity = quantity, ToContainerId = toContainerId, IntoItemId = intoItemId },
            });

        public void StackAll(long containerId) =>
            client.Send(new ClientMessage { StackAll = new StackAll { ContainerId = containerId } });

        public void Buy(string shopId, string typeId, long quantity) =>
            client.Send(new ClientMessage { BuyItem = new BuyItem { ShopId = shopId, TypeId = typeId, Quantity = quantity } });

        public void Sell(string shopId, long itemId, long quantity = 0) =>
            client.Send(new ClientMessage { SellItem = new SellItem { ShopId = shopId, ItemId = itemId, Quantity = quantity } });

        /// <summary>Loads the newest page of the journal, or the next older one.</summary>
        public void LoadJournal(bool older)
        {
            if (JournalLoading) return;
            JournalLoading = true;
            var before = older && journal.Count > 0 ? journal[journal.Count - 1].Id : 0;
            client.Send(new ClientMessage { GetWalletJournal = new GetWalletJournal { BeforeId = before, Limit = JournalPage } });
        }
    }
}
