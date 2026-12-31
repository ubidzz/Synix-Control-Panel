// Synix Control Panel
// Copyright © 2026 Jason Turner (ubidzz). All Rights Reserved.
// For personal, non-commercial use only. See LICENSE.md for the full terms.

using System.Text.RegularExpressions;

namespace Synix_Control_Panel.SynixEngine.Minecraft;

// Fabric predicates and Maven intervals have different syntax. Keep a third result for
// placeholders, snapshots and unsupported predicates so the UI can request manual review.
internal static class MinecraftVersionRanges
{
	private static readonly Regex Number = new(@"^([0-9]+(?:\.[0-9]+)*)(?:-([0-9A-Za-z.-]*))?(?:\+[0-9A-Za-z.-]+)?$",
		RegexOptions.NonBacktracking | RegexOptions.CultureInvariant);
	private static readonly Regex Predicate = new(@"^(>=|<=|!=|>|<|=|\^|~)?(.+)$", RegexOptions.NonBacktracking);

	private sealed record Release(int[] Parts, string[]? Pre)
	{
		internal int Segment(int i) => i < Parts.Length ? Parts[i] : 0;
		internal int Compare(Release other)
		{
			for (int i = 0; i < Math.Max(Parts.Length, other.Parts.Length); i++)
			{
				int result = Segment(i).CompareTo(other.Segment(i));
				if (result != 0) return result;
			}
			if (Pre == null) return other.Pre == null ? 0 : 1;
			if (other.Pre == null) return -1;
			for (int i = 0; i < Math.Min(Pre.Length, other.Pre.Length); i++)
			{
				bool a = int.TryParse(Pre[i], out int left), b = int.TryParse(other.Pre[i], out int right);
				int result = a && b ? left.CompareTo(right) : a != b ? (a ? -1 : 1) : string.CompareOrdinal(Pre[i], other.Pre[i]);
				if (result != 0) return result;
			}
			return Pre.Length.CompareTo(other.Pre.Length);
		}
	}

	private static Release? Parse(string value)
	{
		var match = Number.Match(value);
		if (!match.Success) return null;
		string[] tokens = match.Groups[1].Value.Split('.');
		if (tokens.Length > 16) return null;
		int[] parts = new int[tokens.Length];
		for (int i = 0; i < tokens.Length; i++)
			if (!int.TryParse(tokens[i], out parts[i])) return null;
		return new(parts, match.Groups[2].Success ? match.Groups[2].Value.Split('.', StringSplitOptions.RemoveEmptyEntries) : null);
	}

	internal static bool? Matches(string version, string expression)
	{
		if (version.Length > 200 || expression.Length > 4096) return null;
		expression = expression.Trim();
		if (expression is "" or "*" or "x" or "X") return true;
		var current = Parse(version);
		bool uncertain = false;
		foreach (string raw in expression.Split("||"))
		{
			string part = raw.Trim();
			if (part == version || part == "*") return true;
			bool? result = current == null || part.Length == 0 ? null :
				part[0] is '[' or '(' ? Intervals(current, part) : Predicates(current, part);
			if (result == true) return true;
			if (result == null) uncertain = true;
		}
		return uncertain ? null : false;
	}

	private static bool? Intervals(Release current, string text)
	{
		bool found = false;
		while (true)
		{
			int end = text.IndexOfAny([']', ')']);
			if (end <= 1 || text[0] is not ('[' or '(')) return null;
			string[] edges = text[1..end].Split(',', StringSplitOptions.TrimEntries);
			if (edges.Length == 1 && text[0] == '[' && text[end] == ']' && Parse(edges[0]) is { } exact)
				found |= current.Compare(exact) == 0;
			else if (edges.Length == 2)
			{
				var low = Parse(edges[0]);
				var high = Parse(edges[1]);
				if (low == null && edges[0].Length > 0 || high == null && edges[1].Length > 0 ||
					low == null && high == null || low != null && high != null && low.Compare(high) > 0) return null;
				found |= (low == null || current.Compare(low) >= (text[0] == '[' ? 0 : 1)) &&
					(high == null || current.Compare(high) <= (text[end] == ']' ? 0 : -1));
			}
			else return null;
			if (end == text.Length - 1) return found;
			text = text[(end + 1)..].TrimStart();
			if (!text.StartsWith(',')) return null;
			text = text[1..].TrimStart();
		}
	}

	private static bool? Predicates(Release current, string text)
	{
		string[] tokens = text.Replace(',', ' ').Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
		if (tokens.Length == 0) return null;
		if (tokens.Length == 3 && tokens[1] == "-") tokens = [">=" + tokens[0], "<=" + tokens[2]];
		bool uncertain = false;
		for (int i = 0; i < tokens.Length; i++)
		{
			string token = tokens[i];
			if (token is "*" or "x" or "X") continue;
			if (token is ">=" or "<=" or ">" or "<" or "=" or "!=" or "^" or "~")
			{
				if (++i == tokens.Length) return null;
				token += tokens[i];
			}
			var match = Predicate.Match(token);
			string op = match.Groups[1].Value, value = match.Groups[2].Value;
			bool wildcard = value.EndsWith(".*") || value.EndsWith(".x", StringComparison.OrdinalIgnoreCase);
			if (wildcard && op is not ("" or "=" or "!=")) return null;
			var expected = Parse(wildcard ? value[..^2] : value);
			if (expected == null) { uncertain = true; continue; }
			int comparison = current.Compare(expected);
			bool satisfied = wildcard
				? (op != "!=") == expected.Parts.Select((part, index) => part == current.Segment(index)).All(equal => equal)
				: op switch
				{
					">=" => comparison >= 0, ">" => comparison > 0, "<=" => comparison <= 0,
					"<" => comparison < 0, "!=" => comparison != 0,
					"^" => comparison >= 0 && current.Segment(0) == expected.Segment(0),
					"~" => comparison >= 0 && current.Segment(0) == expected.Segment(0) &&
						current.Segment(1) == expected.Segment(1),
					_ => comparison == 0
				};
			if (!satisfied) return false;
		}
		return uncertain ? null : true;
	}
}
