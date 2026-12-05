using System.Linq;
using UnityEngine.UIElements;

namespace Porchlight.Client.UI
{
    /// <summary>Small behaviours shared by text fields in every window.</summary>
    public static class Fields
    {
        /// <summary>
        /// Keeps only digits in <paramref name="field"/>, as it is typed or
        /// pasted. Register this before any other value-changed callback,
        /// and read <c>field.value</c> there rather than the event's new value.
        /// </summary>
        public static TextField DigitsOnly(this TextField field)
        {
            field.RegisterValueChangedCallback(e =>
            {
                var digits = new string((e.newValue ?? "").Where(char.IsDigit).ToArray());
                if (digits == e.newValue) return;
                var removed = e.newValue.Length - digits.Length;
                var cursor = System.Math.Max(0, field.cursorIndex - removed);
                field.SetValueWithoutNotify(digits);
                field.SelectRange(cursor, cursor);
            });
            return field;
        }
    }
}
