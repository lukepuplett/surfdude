namespace Evoq.Surfdude.Hypertext
{
    using System;
    using System.Runtime.Serialization;

    /// <summary>
    /// A file was given where the control cannot take one, or a field that takes a file was given something
    /// else. It is thrown before anything is sent.
    /// </summary>
    [Serializable]
    public class FileInputException : HypertextException
    {
        public FileInputException()
        {
        }

        public FileInputException(string message) : base(message)
        {
        }

        public FileInputException(string message, Exception innerException) : base(message, innerException)
        {
        }

        protected FileInputException(SerializationInfo info, StreamingContext context) : base(info, context)
        {
        }
    }
}
