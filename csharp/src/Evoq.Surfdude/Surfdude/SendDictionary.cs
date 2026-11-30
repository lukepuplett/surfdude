namespace Evoq.Surfdude
{
    using System;
    using System.Collections;
    using System.Collections.Generic;
    using System.Linq;

    public sealed class SendDictionary : Dictionary<string, string>
    {
        public SendDictionary()
        {
        }

        public SendDictionary(IDictionary<string, string> pairs)
            : base(pairs)
        {
            if (pairs == null)
            {
                throw new ArgumentNullException(nameof(pairs));
            }
        }

        public SendDictionary(object sendModel)
            : base(CreateDictionaryFrom(sendModel))
        {
            if (sendModel == null)
            {
                throw new ArgumentNullException(nameof(sendModel));
            }
        }

        private static IDictionary<string, string> CreateDictionaryFrom(object sendModel)
        {
            if (sendModel is IEnumerable<KeyValuePair<string, string>> sendPairs)
            {
                return sendPairs.ToDictionary(pair => pair.Key, pair => pair.Value);
            }
            else if (sendModel is IDictionary sendDic)
            {
                var sendBag = new Dictionary<string, string>(sendDic.Count);

                foreach (object key in sendDic.Keys)
                {
                    if (sendDic[key] is SendFile)
                    {
                        continue; // a file is sent as a file: see SendFiles
                    }

                    sendBag.Add(key.ToString(), sendDic[key].ToString());
                }

                return sendBag;
            }
            else
            {
                var sendProperties = sendModel.GetType().GetProperties().ToArray();
                var sendBag = new Dictionary<string, string>(sendProperties.Length);

                foreach (var property in sendProperties)
                {
                    object value = property.GetValue(sendModel);

                    if (value is SendFile)
                    {
                        continue; // a file is sent as a file: see SendFiles
                    }

                    sendBag.Add(property.Name, value.ToString());
                }

                return sendBag;
            }
        }
    }
}
