using System.Collections.Generic;

namespace Game.Core
{
    public sealed class WebEntityAction
    {
        public string Id { get; set; } = "";
        public string En { get; set; } = "";
        public string Zh { get; set; } = "";
        public string Command { get; set; } = "";
        public string Input { get; set; } = "";
        public string Confirm { get; set; } = "";
        public string ConfirmZh { get; set; } = "";
        public List<WebEntityAction> Choices { get; set; } = new List<WebEntityAction>();

        // Server-side targeting information; not needed by the browser.
        public string Target { get; set; } = "";
    }

    public sealed class WebEntity
    {
        public string Ref { get; set; } = "";
        public string Type { get; set; } = "";
        public string Name { get; set; } = "";
        public string State { get; set; } = "";
        public string Target { get; set; } = "";
        public List<WebEntityAction> Actions { get; set; } = new List<WebEntityAction>();
    }

    /// <summary>Optional interface so existing rules plugins remain compatible.</summary>
    public interface IWebEntityWorld
    {
        List<WebEntity> BuildWebEntities(string name);
        void AttachWebEntities(string name, PlayContext play);
        string AnnotateWebText(string name, string text, bool enabled);
        CommandResult ExecuteWebEntity(string name, string reference, string action, string choice, string input);
    }

    public static class WebEntityMarkup
    {
        public const char Open = '\uE000';
        public const char Sep = '\uE001';
        public const char Close = '\uE002';

        public static string Wrap(string type, string reference, string text)
        {
            return Open.ToString() + type + "|" + reference + Sep + text + Close;
        }
    }
}
