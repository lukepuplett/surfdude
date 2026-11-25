package surf

import (
	"fmt"
	"net/http"
	"os"
	"path/filepath"
)

// File is a value for a form field that takes a file, such as a photo. Put it in Values like any other
// value, and the control's own enctype decides how it is sent: a multipart/form-data control sends it as
// a file part.
//
//	page.Submit(ctx, "add-photo", surf.Values{"kind": "front", "file": photo})
type File struct {
	// Name is the file name sent with the part, such as front.jpg.
	Name string
	// Data is the file's bytes.
	Data []byte
	// ContentType is the media type sent with the part. Empty means it is worked out from the bytes.
	ContentType string
}

// FileBytes makes a File from bytes already in memory.
func FileBytes(name string, data []byte) File {
	return File{Name: name, Data: data}
}

// FileFromPath reads a file from disk and names it after the last element of its path.
func FileFromPath(path string) (File, error) {
	data, err := os.ReadFile(path)
	if err != nil {
		return File{}, fmt.Errorf("Unable to read the file %q for upload. %w", path, err)
	}

	return File{Name: filepath.Base(path), Data: data}, nil
}

// contentType is the media type to send for the file: the one given, or the one the bytes look like.
func (f File) contentType() string {
	if f.ContentType != "" {
		return f.ContentType
	}

	return http.DetectContentType(f.Data)
}
