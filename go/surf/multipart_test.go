package surf_test

import (
	"bytes"
	"context"
	"io"
	"mime"
	"mime/multipart"
	"net/http"
	"net/http/httptest"
	"os"
	"path/filepath"
	"strings"
	"testing"

	"github.com/lukepuplett/surfdude/go/dialects/agenttrader"
	"github.com/lukepuplett/surfdude/go/surf"
)

// Feature: Uploading a file through a form (multipart/form-data)
//
// A control whose enctype is multipart/form-data takes files. A journey passes a surf.File for the field
// and the library sends a file part, with the other fields as ordinary form fields. Nothing in the
// journey names a path, a method or an encoding: all three come from the control.

const uploadAction = `{"rel":"add-photo","action":"/photos","method":"POST","enctype":"multipart/form-data",` +
	`"fields":[` +
	`{"name":"kind","required":true,"schema":{"type":"string","enum":["front","rear","odometer"]}},` +
	`{"name":"caption","required":false,"schema":{"type":"string"}},` +
	`{"name":"file","required":true,"schema":{"type":"string","format":"binary"}}]}`

// received is what the upload route saw.
type received struct {
	contentType string
	fields      map[string]string
	filename    string
	partType    string
	data        []byte
}

func uploadServer(t *testing.T) (*httptest.Server, *received) {
	t.Helper()
	got := &received{fields: map[string]string{}}
	mux := http.NewServeMux()
	envelope := func(w http.ResponseWriter, status int, body string) {
		w.Header().Set("Content-Type", "application/json")
		w.Header().Add("Link", profile)
		w.WriteHeader(status)
		_, _ = io.WriteString(w, body)
	}
	mux.HandleFunc("GET /{$}", func(w http.ResponseWriter, r *http.Request) {
		envelope(w, 200, `{"status":200,"message":"OK","data":[{"name":"Fake"}],"_actions":[`+uploadAction+`]}`)
	})
	mux.HandleFunc("POST /photos", func(w http.ResponseWriter, r *http.Request) {
		got.contentType = r.Header.Get("Content-Type")
		mediaType, params, err := mime.ParseMediaType(got.contentType)
		if err != nil || mediaType != "multipart/form-data" {
			envelope(w, 415, `{"status":415,"message":"Not multipart","data":[]}`)
			return
		}
		reader := multipart.NewReader(r.Body, params["boundary"])
		for {
			part, err := reader.NextPart()
			if err != nil {
				break
			}
			body, _ := io.ReadAll(part)
			if part.FileName() != "" {
				got.filename, got.partType, got.data = part.FileName(), part.Header.Get("Content-Type"), body
			} else {
				got.fields[part.FormName()] = string(body)
			}
		}
		envelope(w, 201, `{"status":201,"message":"Created","data":[{"id":"pho_1"}]}`)
	})
	srv := httptest.NewServer(mux)
	t.Cleanup(srv.Close)

	return srv, got
}

func uploadPage(t *testing.T, srv *httptest.Server) *surf.Page {
	t.Helper()
	s, err := surf.New(srv.URL+"/", surf.WithDialects(agenttrader.New()))
	if err != nil {
		t.Fatal(err)
	}
	home, err := s.Root(context.Background())
	if err != nil {
		t.Fatal(err)
	}

	return home
}

// Scenario: a file value is sent as a file part and the other values as form fields
//
//	Given a control with enctype multipart/form-data and a binary field
//	When a journey submits a surf.File and two text values
//	Then the server receives a multipart body with the file's name, type and exact bytes, and the text fields
func TestSubmit_SendsAFileAsAMultipartPart(t *testing.T) {
	srv, got := uploadServer(t)
	photo := bytes.Repeat([]byte{0xFF, 0xD8, 0xFF, 0xE0, 1, 2, 3}, 100) // starts like a JPEG

	_, err := uploadPage(t, srv).Submit(context.Background(), "add-photo", surf.Values{
		"kind": "front", "caption": "Front, near side", "file": surf.File{Name: "front.jpg", Data: photo, ContentType: "image/jpeg"},
	})

	if err != nil {
		t.Fatalf("the upload was refused: %v", err)
	}
	if !strings.HasPrefix(got.contentType, "multipart/form-data; boundary=") {
		t.Errorf("the body should be multipart/form-data with a boundary, got %q", got.contentType)
	}
	if got.filename != "front.jpg" || got.partType != "image/jpeg" || !bytes.Equal(got.data, photo) {
		t.Errorf("the file part was %q (%s, %d bytes), want front.jpg, image/jpeg and the same %d bytes", got.filename, got.partType, len(got.data), len(photo))
	}
	if got.fields["kind"] != "front" || got.fields["caption"] != "Front, near side" {
		t.Errorf("the text fields were %v, want kind and caption", got.fields)
	}
	if _, leaked := got.fields["file"]; leaked {
		t.Error("the file must travel as a file part, not as a text field")
	}
}

// Scenario: with no content type given it is worked out from the bytes
func TestFileBytes_TheTypeIsWorkedOutFromTheBytes(t *testing.T) {
	srv, got := uploadServer(t)
	png := []byte("\x89PNG\r\n\x1a\n" + strings.Repeat("x", 40))

	_, err := uploadPage(t, srv).Submit(context.Background(), "add-photo", surf.Values{"kind": "rear", "file": surf.FileBytes("rear.png", png)})

	if err != nil || got.partType != "image/png" {
		t.Fatalf("err = %v and the part type = %q, want image/png from the PNG signature", err, got.partType)
	}
}

// Scenario: a file read from disk takes the file's name
func TestFileFromPath_ReadsTheFileAndNamesItAfterThePath(t *testing.T) {
	path := filepath.Join(t.TempDir(), "odometer.jpg")
	if err := os.WriteFile(path, []byte("\xff\xd8\xff\xe0 odometer"), 0o600); err != nil {
		t.Fatal(err)
	}
	srv, got := uploadServer(t)

	file, err := surf.FileFromPath(path)
	if err != nil {
		t.Fatal(err)
	}
	if _, err := uploadPage(t, srv).Submit(context.Background(), "add-photo", surf.Values{"kind": "odometer", "file": file}); err != nil {
		t.Fatal(err)
	}

	if got.filename != "odometer.jpg" || !bytes.Equal(got.data, []byte("\xff\xd8\xff\xe0 odometer")) {
		t.Errorf("the part was %q with %q, want odometer.jpg and the file's bytes", got.filename, got.data)
	}
	if _, err := surf.FileFromPath(filepath.Join(t.TempDir(), "missing.jpg")); err == nil || !strings.Contains(err.Error(), "missing.jpg") {
		t.Errorf("a missing file should be an error naming it, got %v", err)
	}
}

// Scenario: a file given to a control that is not multipart is refused, not turned into odd JSON
func TestSubmit_ARefusesAFileForAControlThatIsNotMultipart(t *testing.T) {
	a := newAuthServer(t)
	s, err := surf.New(a.URL+"/", surf.WithDialects(agenttrader.New()))
	if err != nil {
		t.Fatal(err)
	}
	home, _ := s.Root(context.Background())

	// make-offer is a JSON control with no schema on its fields, so only the encoding can refuse the file.
	_, err = home.Submit(context.Background(), "make-offer", surf.Values{"amount": surf.FileBytes("a.jpg", []byte{1})}, surf.Unchecked())

	if err == nil || !strings.Contains(err.Error(), "cannot take a file") {
		t.Fatalf("err = %v, want it to say the control cannot take a file", err)
	}
}

// Scenario: the form's own schema is checked before anything is sent
//
//	Given a binary field and a text field
//	When a journey gives text for the binary field, or a file for the text field
//	Then each is refused before sending, saying what the field takes
func TestSubmit_ChecksAFileFieldAgainstItsSchema(t *testing.T) {
	srv, got := uploadServer(t)
	page := uploadPage(t, srv)

	_, textForFile := page.Submit(context.Background(), "add-photo", surf.Values{"kind": "front", "file": "front.jpg"})
	_, fileForText := page.Submit(context.Background(), "add-photo", surf.Values{
		"kind": "front", "caption": surf.FileBytes("a.jpg", []byte{1}), "file": surf.FileBytes("front.jpg", []byte{1}),
	})

	if textForFile == nil || !strings.Contains(textForFile.Error(), "file") {
		t.Errorf("text for a binary field should be refused saying it must be a file, got %v", textForFile)
	}
	if fileForText == nil || !strings.Contains(fileForText.Error(), "text") {
		t.Errorf("a file for a text field should be refused saying it must be text, got %v", fileForText)
	}
	if got.contentType != "" {
		t.Errorf("nothing should have been sent, but the server saw %q", got.contentType)
	}
}
