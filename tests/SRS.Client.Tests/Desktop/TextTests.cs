using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SRS.Client.Desktop;
using SRS.Client.ViewModels;
using SRS.Texts;

namespace SRS.Client.Tests.Desktop;

[TestClass]
[DoNotParallelize]
public class TextTests
{
    [TestMethod]
    public void EveryTextIsTranslatedWithTheSamePlaceholders()
    {
        foreach (var texts in new[] { ClientTexts.ResourceManager, SRS.Texts.Properties.Resources.ResourceManager })
        {
            var english = texts.GetResourceSet(CultureInfo.InvariantCulture, true, false)!.Cast<DictionaryEntry>()
                .ToDictionary(text => (string)text.Key, text => text.Value as string);
            var chinese = texts.GetResourceSet(new CultureInfo("zh"), true, false)!.Cast<DictionaryEntry>()
                .ToDictionary(text => (string)text.Key, text => text.Value as string);
            CollectionAssert.AreEquivalent(english.Keys, chinese.Keys);
            foreach (var (key, text) in english) Assert.AreEqual(Placeholders(text), Placeholders(chinese[key]), key);
        }
    }

    /// <summary>The words of the view models are English on their own. The desktop clients say the same, in every language.</summary>
    [TestMethod]
    public void TheWordsOfTheViewModelsAreTranslated()
    {
        var before = ClientTexts.Culture;
        try
        {
            ClientTexts.Culture = CultureInfo.InvariantCulture;
            var english = TranslatedWords.Get();
            foreach (var property in Words)
                Assert.AreEqual(Text(property, new ClientWords()), Text(property, english), property.Name);

            ClientTexts.Culture = new CultureInfo("zh");
            var chinese = TranslatedWords.Get();
            foreach (var property in Words)
                Assert.AreNotEqual(Text(property, english), Text(property, chinese), property.Name);
        }
        finally
        {
            ClientTexts.Culture = before;
        }
    }

    private static IEnumerable<PropertyInfo> Words =>
        typeof(ClientWords).GetProperties().Where(property => property.PropertyType == typeof(string));

    private static string Text(PropertyInfo property, ClientWords words)
    {
        return ((string)property.GetValue(words))!.ReplaceLineEndings();
    }

    private static string Placeholders(string text)
    {
        return string.Join("", Regex.Matches(text ?? "", @"\{\d\}").Select(match => match.Value).Order());
    }
}
