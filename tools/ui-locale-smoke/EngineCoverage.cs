using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using Linguini.Syntax.Ast;
using Linguini.Syntax.Parser;
using OpenRA;
using FS = OpenRA.FileSystem.FileSystem;

static class EngineCoverage
{
	public static void Check(Manifest manifest, FS files, string inventory, string englishFallback, string output)
	{
		var expected = File.ReadAllLines(inventory).ToHashSet(StringComparer.Ordinal);
		var english = new Dictionary<string, Dictionary<string, Pattern>>(StringComparer.Ordinal);
		foreach (var path in manifest.FluentMessages.SkipLast(1))
			foreach (var (id, patterns) in Read(files, path))
				english[id] = patterns;

		var overlayPath = manifest.FluentMessages.Last();
		var russian = Read(files, overlayPath);
		if (!expected.SetEquals(russian.Keys))
			throw new InvalidDataException($"Russian catalog differs from inventory. Missing: {string.Join(", ", expected.Except(russian.Keys))}. Extra: {string.Join(", ", russian.Keys.Except(expected))}.");

		using var stream = new StreamReader(files.Open(overlayPath));
		var overlay = new OpenRA.FluentBundle(manifest.FluentCulture, stream.ReadToEnd(),
			error => throw new InvalidDataException(error.Message));
		var fallback = new OpenRA.FluentBundle(manifest.FluentCulture, manifest.FluentMessages.RemoveAt(manifest.FluentMessages.Length - 1), files,
			error => throw new InvalidDataException(error.Message));

		var resolved = new SortedDictionary<string, int>(StringComparer.Ordinal);
		var differsFromEnglish = new SortedSet<string>(StringComparer.Ordinal);
		foreach (var (id, patterns) in russian)
		{
			if (!english.TryGetValue(id, out var original) || !patterns.Keys.ToHashSet().SetEquals(original.Keys))
				throw new InvalidDataException($"Fluent value or attribute mismatch for {id}.");

			foreach (var (field, pattern) in patterns)
			{
				var key = field.Length == 0 ? id : $"{id}.{field}";
				if (Shape(pattern) != Shape(original[field]))
					throw new InvalidDataException($"Fluent placeable or variant mismatch for {key}.");

				// A term is resolved through each message that references it.
				if (id.StartsWith('-'))
					continue;

				var scenarios = Samples(pattern);
				foreach (var scenario in scenarios)
				{
					if (!overlay.TryGetMessage(key, out var localized, scenario) || string.IsNullOrWhiteSpace(localized) ||
						!FluentProvider.TryGetMessage(key, out var actual, scenario) || actual != localized ||
						!fallback.TryGetMessage(key, out var baseText, scenario) || string.IsNullOrWhiteSpace(baseText))
						throw new InvalidDataException($"Production Fluent resolution failed for {key}.");

					if (baseText.Contains("MODIFIER", StringComparison.Ordinal) && !actual.Contains("MODIFIER", StringComparison.Ordinal))
						throw new InvalidDataException($"Runtime MODIFIER token missing from {key}.");

					if (actual != baseText)
						differsFromEnglish.Add(key);
				}

				resolved.Add(key, scenarios.Count);
			}
		}

		var fallbackResolved = new SortedDictionary<string, int>(StringComparer.Ordinal);
		foreach (var id in File.ReadAllLines(englishFallback))
		{
			if (russian.ContainsKey(id) || !english.TryGetValue(id, out var patterns))
				throw new InvalidDataException($"Expected uncovered English Fluent key {id}.");

			foreach (var (field, pattern) in patterns)
			{
				var key = field.Length == 0 ? id : $"{id}.{field}";
				var scenarios = Samples(pattern);
				foreach (var scenario in scenarios)
					if (!fallback.TryGetMessage(key, out var baseText, scenario) || string.IsNullOrWhiteSpace(baseText) ||
						!FluentProvider.TryGetMessage(key, out var actual, scenario) || actual != baseText)
						throw new InvalidDataException($"English fallback failed for {key}.");

				fallbackResolved.Add(key, scenarios.Count);
			}
		}

		File.WriteAllText(output, JsonSerializer.Serialize(new
		{
			messages = russian.Keys.Count(id => !id.StartsWith('-')),
			terms = russian.Keys.Count(id => id.StartsWith('-')),
			patterns = resolved.Count,
			resolutionCalls = resolved.Values.Sum(),
			identicalToEnglish = resolved.Keys.Except(differsFromEnglish),
			fallbackResolved,
			resolved,
		}, new JsonSerializerOptions { WriteIndented = true }) + "\n");
	}

	static Dictionary<string, Dictionary<string, Pattern>> Read(FS files, string path)
	{
		using var reader = new StreamReader(files.Open(path));
		var resource = new LinguiniParser(reader).Parse();
		if (resource.Errors.Count != 0)
			throw new InvalidDataException($"Fluent parse error in {path}: {resource.Errors[0].Message}");

		var entries = new Dictionary<string, Dictionary<string, Pattern>>(StringComparer.Ordinal);
		foreach (var entry in resource.Entries)
		{
			switch (entry)
			{
				case AstMessage message:
					entries.Add(message.Id.Name.ToString(), Patterns(message.Value, message.Attributes));
					break;
				case AstTerm term:
					entries.Add("-" + term.Id.Name, Patterns(term.Value, term.Attributes));
					break;
			}
		}

		return entries;
	}

	static Dictionary<string, Pattern> Patterns(Pattern value, IEnumerable<Linguini.Syntax.Ast.Attribute> attributes)
	{
		var patterns = attributes.ToDictionary(attribute => attribute.Id.Name.ToString(), attribute => attribute.Value);
		if (value != null)
			patterns.Add("", value);

		return patterns;
	}

	static string Shape(Pattern pattern)
	{
		return string.Join(",", pattern.Elements.OfType<Placeable>().Select(p => Shape(p.Expression)).Order(StringComparer.Ordinal));
	}

	static string Shape(IExpression expression)
	{
		return expression switch
		{
			VariableReference variable => "$" + variable.Id.Name,
			TermReference term => $"-{term.Id.Name}.{term.Attribute?.Name}",
			MessageReference message => $"{message.Id.Name}.{message.Attribute?.Name}",
			TextLiteral text => $"text({text.Value})",
			NumberLiteral number => $"number({number.Value})",
			SelectExpression select => Shape(select.Selector) + "->" + string.Join("|",
				select.Variants.Select(variant => $"{variant.Type}:{variant.Key}:{variant.IsDefault}({Shape(variant.Value)})").Order(StringComparer.Ordinal)),
			Placeable placeable => Shape(placeable.Expression),
			_ => throw new InvalidDataException($"Unsupported Fluent expression {expression.GetType().Name}."),
		};
	}

	static List<object[]> Samples(Pattern pattern)
	{
		var values = new SortedDictionary<string, HashSet<object>>(StringComparer.Ordinal);
		Visit(pattern);
		var samples = new List<object[]> { Array.Empty<object>() };
		foreach (var (name, choices) in values)
			samples = samples.SelectMany(sample => choices.Select(choice => sample.Concat([name, choice]).ToArray())).ToList();

		return samples;

		void Visit(Pattern current)
		{
			foreach (var placeable in current.Elements.OfType<Placeable>())
			{
				switch (placeable.Expression)
				{
					case VariableReference variable:
						values.TryAdd(variable.Id.Name.ToString(), []);
						break;
					case SelectExpression { Selector: VariableReference selector } select:
						var name = selector.Id.Name.ToString();
						values.TryAdd(name, []);
						foreach (var variant in select.Variants)
						{
							var key = variant.Key.ToString();
							var choice = variant.Type == VariantType.NumberLiteral
								? (object)double.Parse(key, CultureInfo.InvariantCulture)
								: key switch { "one" => 1, "other" => 2, _ => key };
							values[name].Add(choice);
							Visit(variant.Value);
						}

						break;
				}
			}

			if (current == pattern)
				foreach (var (name, choices) in values)
					if (choices.Count == 0)
						choices.Add(name is "count" or "fps" or "time" ? 17 : "OPW10");
		}
	}
}
