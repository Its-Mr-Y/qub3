using System.Collections.Generic;
using Newtonsoft.Json.Linq;

namespace Qub3.Native
{
    // Wire shape (server.js todoMsg / welcome.todo): { title, sub, items: [{ t, done }] }. Plain text only.
    // Game.cs must call MenuDevNotesStore.Accept(m["todo"]) on welcome and on t:"todo" (see report).
    public static class MenuDevNotesJson
    {
        public static MenuParity.DevNotes Parse(JToken todo)
        {
            var items = new List<KeyValuePair<string, bool>>();
            if (todo is JObject o && o["items"] is JArray a)
                foreach (var x in a)
                {
                    if (!(x is JObject io) || io["t"]?.Type != JTokenType.String) continue;
                    items.Add(new KeyValuePair<string, bool>((string)io["t"], io["done"]?.Type == JTokenType.Boolean && (bool)io["done"]));
                }
            string title = (todo as JObject)?["title"]?.Type == JTokenType.String ? (string)todo["title"] : null;
            string sub = (todo as JObject)?["sub"]?.Type == JTokenType.String ? (string)todo["sub"] : null;
            return MenuParity.BuildDevNotes(title, sub, items);
        }
    }

    // Main-thread holder so the Esc menu can show the latest accepted notes without owning Game.cs.
    public static class MenuDevNotesStore
    {
        public static MenuParity.DevNotes Current { get; private set; } = new MenuParity.DevNotes();
        public static void Accept(JToken todo) { Current = MenuDevNotesJson.Parse(todo); }
        public static void Clear() { Current = new MenuParity.DevNotes(); }
    }
}
