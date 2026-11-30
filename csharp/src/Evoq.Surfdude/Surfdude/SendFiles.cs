namespace Evoq.Surfdude
{
    using System.Collections;
    using System.Collections.Generic;
    using System.Linq;

    /// <summary>
    /// Picks the files out of a send model, so they are sent as files and not turned into text. The text
    /// values are what <see cref="SendDictionary"/> keeps.
    /// </summary>
    internal static class SendFiles
    {
        public static IDictionary<string, SendFile> From(object sendModel)
        {
            var files = new Dictionary<string, SendFile>();

            if (sendModel == null || sendModel is IEnumerable<KeyValuePair<string, string>>)
            {
                return files;
            }

            if (sendModel is IDictionary dictionary)
            {
                foreach (object key in dictionary.Keys)
                {
                    if (dictionary[key] is SendFile file)
                    {
                        files.Add(key.ToString(), file);
                    }
                }

                return files;
            }

            foreach (var property in sendModel.GetType().GetProperties().Where(p => p.GetIndexParameters().Length == 0))
            {
                if (property.GetValue(sendModel) is SendFile file)
                {
                    files.Add(property.Name, file);
                }
            }

            return files;
        }
    }
}
