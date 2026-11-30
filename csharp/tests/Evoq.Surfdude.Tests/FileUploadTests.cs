namespace Evoq.Surfdude.Tests
{
    using Evoq.Surfdude.Hypertext;
    using Evoq.Surfdude.Hypertext.AgentTrader;
    using Evoq.Surfdude.Hypertext.Http;
    using System.Net;
    using System.Net.Http;
    using System.Text;

    /// <summary>
    /// Sending a file through a form (the same rules as Go and Python): a control whose enctype is
    /// multipart/form-data sends a <see cref="SendFile"/> as a file part and every other value as an ordinary
    /// form field. A field with format binary must be given a file and a file fits no other field, both
    /// checked before anything is sent.
    /// </summary>
    public class FileUploadTests
    {
        private const string Page =
            "{\"status\":200,\"message\":\"OK\",\"data\":[],\"_actions\":[" +
            "{\"rel\":\"add-photo\",\"title\":\"Add a photo\",\"action\":\"/listings/lst_1/photos\",\"method\":\"POST\"," +
            "\"enctype\":\"multipart/form-data\",\"fields\":[" +
            "{\"name\":\"kind\",\"required\":true,\"schema\":{\"type\":\"string\"}}," +
            "{\"name\":\"caption\",\"schema\":{\"type\":\"string\"}}," +
            "{\"name\":\"file\",\"required\":true,\"schema\":{\"type\":\"string\",\"format\":\"binary\"}}]}," +
            "{\"rel\":\"set-note\",\"title\":\"Set a note\",\"action\":\"/note\",\"method\":\"POST\"," +
            "\"enctype\":\"application/json\",\"fields\":[{\"name\":\"note\",\"required\":true,\"schema\":{\"type\":\"string\"}}]}]}";

        // Bytes that are not text: a JPEG signature, a zero byte and a byte over 0x7F.
        private static readonly byte[] Jpeg = { 0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x10, 0x80, 0x7F, 0xFF, 0xD9 };

        private static async Task<IHypertextResource> ReadPageAsync()
        {
            var response = new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(Page, Encoding.UTF8, "application/json"),
                RequestMessage = new HttpRequestMessage(HttpMethod.Get, "https://example.test/"),
            };

            return await new AgentTraderResourceFormatter().ReadAsResourceAsync(response);
        }

        private static async Task<HttpRequestMessage> BuildAsync(string rel, Dictionary<string, string> values, Dictionary<string, SendFile> files)
        {
            var resource = await ReadPageAsync();

            return ((IHypertextFileRequestBuilder)new AgentTraderResourceFormatter()).BuildRequest(values, files, resource.GetControl(rel));
        }

        private static async Task<string> BodyAsLatin1Async(HttpRequestMessage request)
        {
            // One char per byte, so the file's bytes can be looked for in the text without being damaged.
            return Encoding.Latin1.GetString(await request.Content.ReadAsByteArrayAsync());
        }

        // Scenario: a file is sent as a multipart file part and the other values as form fields
        //
        //   Given a control with enctype multipart/form-data and a binary field
        //   When the journey submits kind and a file
        //   Then the body is multipart, the file part carries its name, media type and exact bytes,
        //   And kind is an ordinary field
        [Fact]
        public async Task BuildRequest__when_a_file_is_given__then_it_is_a_multipart_file_part_with_the_exact_bytes()
        {
            var request = await BuildAsync("add-photo",
                new Dictionary<string, string> { ["kind"] = "front" },
                new Dictionary<string, SendFile> { ["file"] = SendFile.FromBytes("front.jpg", Jpeg) });

            string body = await BodyAsLatin1Async(request);

            Assert.Equal("multipart/form-data", request.Content.Headers.ContentType.MediaType);
            Assert.Equal(HttpMethod.Post, request.Method);
            Assert.Contains("name=file", body);
            Assert.Contains("filename=front.jpg", body);
            Assert.Contains("Content-Type: image/jpeg", body);
            Assert.Contains(Encoding.Latin1.GetString(Jpeg), body);
            Assert.Contains("name=kind", body);
            Assert.Contains("front", body);
        }

        // Scenario: the part type is given, or worked out from the bytes, then the name
        [Fact]
        public void SendFile__when_no_type_is_given__then_it_is_worked_out_from_the_bytes()
        {
            Assert.Equal("image/jpeg", SendFile.FromBytes("x", Jpeg).ContentType);
            Assert.Equal("image/png", SendFile.FromBytes("x", new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0 }).ContentType);
            Assert.Equal("application/pdf", SendFile.FromBytes("x", Encoding.ASCII.GetBytes("%PDF-1.7")).ContentType);
            Assert.Equal("application/octet-stream", SendFile.FromBytes("x", new byte[] { 1, 2, 3 }).ContentType);
            Assert.Equal("image/webp", new SendFile("x", Jpeg, "image/webp").ContentType);
        }

        // Scenario: a file read from disk is named after the last element of its path
        [Fact]
        public void SendFile__when_read_from_a_path__then_it_has_the_bytes_and_the_file_name()
        {
            string path = Path.Combine(Path.GetTempPath(), "surfdude-front-" + Guid.NewGuid().ToString("N") + ".jpg");
            File.WriteAllBytes(path, Jpeg);
            try
            {
                var file = SendFile.FromPath(path);

                Assert.Equal(Path.GetFileName(path), file.Name);
                Assert.Equal(Jpeg, file.Data);
            }
            finally
            {
                File.Delete(path);
            }
        }

        [Fact]
        public void SendFile__when_the_path_is_missing__then_the_error_names_it()
        {
            string path = Path.Combine(Path.GetTempPath(), "surfdude-no-such-file.jpg");

            var error = Assert.Throws<FileNotFoundException>(() => SendFile.FromPath(path));

            Assert.Contains("surfdude-no-such-file.jpg", error.Message);
        }

        // Scenario: a file given to a control that is not multipart is refused, and nothing is sent
        [Fact]
        public async Task BuildRequest__when_a_file_is_given_to_a_control_that_is_not_multipart__then_it_is_refused_clearly()
        {
            var error = await Assert.ThrowsAsync<FileInputException>(() => BuildAsync("set-note",
                new Dictionary<string, string>(),
                new Dictionary<string, SendFile> { ["note"] = SendFile.FromBytes("n.txt", new byte[] { 1 }) }));

            Assert.Contains("multipart/form-data", error.Message);
        }

        // Scenario: the file field is checked against its schema
        //
        //   Given a binary field and a text field
        //   When a file is given for the text field, or text for the binary field, or no file at all
        //   Then each is refused before anything is sent
        [Fact]
        public async Task BuildRequest__when_a_file_is_given_for_a_text_field__then_it_is_refused()
        {
            var error = await Assert.ThrowsAsync<FileInputException>(() => BuildAsync("add-photo",
                new Dictionary<string, string> { ["kind"] = "front" },
                new Dictionary<string, SendFile>
                {
                    ["file"] = SendFile.FromBytes("front.jpg", Jpeg),
                    ["caption"] = SendFile.FromBytes("c.jpg", Jpeg),
                }));

            Assert.Contains("caption", error.Message);
        }

        [Fact]
        public async Task BuildRequest__when_text_is_given_for_the_binary_field__then_it_is_refused()
        {
            var error = await Assert.ThrowsAsync<FileInputException>(() => BuildAsync("add-photo",
                new Dictionary<string, string> { ["kind"] = "front", ["file"] = "front.jpg" },
                new Dictionary<string, SendFile>()));

            Assert.Contains("file", error.Message);
        }

        [Fact]
        public async Task BuildRequest__when_the_required_file_is_missing__then_it_is_a_missing_input()
        {
            await Assert.ThrowsAsync<MissingInputException>(() => BuildAsync("add-photo",
                new Dictionary<string, string> { ["kind"] = "front" },
                new Dictionary<string, SendFile>()));
        }

        [Fact]
        public async Task BuildRequest__when_a_file_names_no_input_on_the_control__then_it_is_an_unexpected_input()
        {
            await Assert.ThrowsAsync<UnexpectedInputsException>(() => BuildAsync("add-photo",
                new Dictionary<string, string> { ["kind"] = "front" },
                new Dictionary<string, SendFile>
                {
                    ["file"] = SendFile.FromBytes("front.jpg", Jpeg),
                    ["selfie"] = SendFile.FromBytes("s.jpg", Jpeg),
                }));
        }

        // Scenario: a whole journey sends the file: the front door offers add-photo, the journey submits it
        //
        //   Given a server whose front door offers add-photo with a binary file field
        //   When a journey submits add-photo with kind and a SendFile
        //   Then the server receives one POST to the control's address, multipart, with the exact bytes
        [Fact]
        public async Task Journey__when_a_submit_carries_a_file__then_the_server_gets_a_multipart_post_with_the_exact_bytes()
        {
            var server = new PhotoServer();

            await AgentTraderSurfer.For("https://example.test/")
                .WithHttpClient(new HttpClient(server))
                .Wave()
                .FromRoot()
                .ThenSubmit("add-photo", new { kind = "front", file = SendFile.FromBytes("front.jpg", Jpeg) })
                .GoAsync();

            Assert.Equal("/listings/lst_1/photos", server.PostPath);
            Assert.Equal("multipart/form-data", server.PostContentType);
            Assert.Contains(Encoding.Latin1.GetString(Jpeg), server.PostBody);
            Assert.Contains("filename=front.jpg", server.PostBody);
        }

        private sealed class PhotoServer : HttpMessageHandler
        {
            public string PostPath { get; private set; }

            public string PostContentType { get; private set; }

            public string PostBody { get; private set; }

            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                if (request.Method == HttpMethod.Post)
                {
                    this.PostPath = request.RequestUri.AbsolutePath;
                    this.PostContentType = request.Content.Headers.ContentType.MediaType;
                    this.PostBody = Encoding.Latin1.GetString(await request.Content.ReadAsByteArrayAsync());
                }

                var response = new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(Page, Encoding.UTF8, "application/json"),
                    RequestMessage = request,
                };
                response.Headers.TryAddWithoutValidation("Link", "<https://agenttrader.net/profiles/envelope>; rel=\"profile\"");

                return response;
            }
        }

        // Scenario: a journey passes the file as a value in its send model
        //
        //   Given a send model with a text property and a SendFile property
        //   Then the text goes in the string dictionary and the file is split out, not turned into text
        [Fact]
        public void SendValues__when_the_model_holds_a_file__then_the_file_is_split_out_and_not_stringified()
        {
            var model = new { kind = "front", file = SendFile.FromBytes("front.jpg", Jpeg) };

            var pairs = new SendDictionary(model);
            var files = SendFiles.From(model);

            Assert.Equal("front", pairs["kind"]);
            Assert.False(pairs.ContainsKey("file"), "a file must not be turned into text in the string values");
            Assert.Equal("front.jpg", files["file"].Name);
        }

        [Fact]
        public void SendValues__when_a_dictionary_holds_a_file__then_it_is_split_out_too()
        {
            var model = new Dictionary<string, object> { ["kind"] = "front", ["file"] = SendFile.FromBytes("front.jpg", Jpeg) };

            Assert.False(new SendDictionary(model).ContainsKey("file"));
            Assert.Equal("front.jpg", SendFiles.From(model)["file"].Name);
        }
    }
}
