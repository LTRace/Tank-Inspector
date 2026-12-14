using System.Globalization;
using System.Xml;

namespace Smellyriver.TankInspector.Modeling
{
	public static class XmlReaderExtensions
	{
		/// <summary>
		/// Since WoT 1.10 many scalar values are written per level (e.g. "0.9 0.885" = normal / specialization slot).
		/// Scalar readers take the first value.
		/// </summary>
		internal static string FirstToken(string value)
		{
			if (string.IsNullOrEmpty(value))
				return value;
			value = value.Trim();
			var space = value.IndexOfAny(new[] { ' ', '\t', '\r', '\n' });
			return space < 0 ? value : value.Substring(0, space);
		}

		public static void Read(this XmlReader reader, out double value)
		{
			var stringValue = FirstToken(reader.ReadString());
			value = string.IsNullOrEmpty(stringValue) ? default(double) : double.Parse(stringValue, CultureInfo.InvariantCulture);
		}

		public static void Read(this XmlReader reader, out float value)
		{
			var stringValue = FirstToken(reader.ReadString());
			value = string.IsNullOrEmpty(stringValue) ? default(float) : float.Parse(stringValue, CultureInfo.InvariantCulture);
		}

		public static void Read(this XmlReader reader, out int value)
		{
			var stringValue = reader.ReadString();
			value = string.IsNullOrEmpty(stringValue) ? default(int) : int.Parse(stringValue, CultureInfo.InvariantCulture);
		}

		public static void Read(this XmlReader reader, out uint value)
		{
			var stringValue = reader.ReadString();
			value = string.IsNullOrEmpty(stringValue) ? default(uint) : uint.Parse(stringValue, CultureInfo.InvariantCulture);
		}

		public static void Read(this XmlReader reader, out bool value)
		{
			var stringValue = reader.ReadString();
			value = !string.IsNullOrEmpty(stringValue) && bool.Parse(stringValue);
		}

		public static void Read(this XmlReader reader, out string value)
		{
			value = reader.ReadString().Trim();
		}

		internal static void ReadLocalized(this XmlReader reader, Database database, out string value)
		{
			value = database.TextData.GetText(reader.ReadString());
		}

		public static void Read(this XmlReader reader, out int price, out CurrencyType currencyType)
		{
			if (!reader.IsStartElement())
			{
				reader.Read(out double doublePrice);
				price = (int)doublePrice;
			}
			else
				price = 0;

			currencyType = CurrencyType.Credit;
			// the currency is given by a child tag: <gold/>, <crystal/>, <equipCoin/>, <credits/> ...
			while (reader.IsStartElement())
			{
				switch (reader.Name)
				{
					case "gold":
						currencyType = CurrencyType.Gold;
						break;
					case "crystal":
						currencyType = CurrencyType.Crystal;
						break;
					case "equipCoin":
						currencyType = CurrencyType.EquipCoin;
						break;
					case "credits":
						currencyType = CurrencyType.Credit;
						break;
					default:
						currencyType = CurrencyType.Other;
						break;
				}
				reader.Skip(); // skips the whole currency element, including its (empty) content and end tag
			}
		}

		public static void Read<T>(this XmlReader reader, out T value)
			where T : IDeserializable, new()
		{
			value = new T();
			value.Deserialize(reader);
		}

	}
}
