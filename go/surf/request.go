package surf

import (
	"bytes"
	"context"
	"encoding/json"
	"fmt"
	"io"
	"mime"
	"mime/multipart"
	"net/http"
	"net/textproto"
	"net/url"
	"sort"
	"strings"

	"github.com/lukepuplett/surfdude/go/dialect"
	"github.com/lukepuplett/surfdude/go/hypertext"
)

// buildRequest turns a control and the values for it into an HTTP request. Nothing in a journey
// names a path or a method: both come from the control.
func buildRequest(ctx context.Context, reg *dialect.Registry, base *url.URL, c hypertext.Control, vals map[string]any, token string) (*http.Request, error) {
	target, used := expand(c.Href, vals)
	u, err := base.Parse(target)
	if err != nil {
		return nil, fmt.Errorf("Unable to follow %q. Its address %q is not a valid URL: %w", c.Rel, c.Href, err)
	}

	rest := map[string]any{}
	for k, v := range vals {
		if !used[k] {
			rest[k] = v
		}
	}

	method := c.HTTPMethod()
	var body io.Reader
	contentType := ""

	switch method {
	case http.MethodGet, http.MethodHead, http.MethodDelete:
		if len(rest) > 0 {
			q := u.Query()
			for k, v := range rest {
				addQuery(q, k, v)
			}
			u.RawQuery = q.Encode()
		}
	default:
		if len(rest) > 0 {
			enc := c.Enctype
			if enc == "" {
				if d, ok := reg.First(); ok {
					enc = d.BodyType()
				}
			}
			switch {
			case strings.HasPrefix(enc, "multipart/form-data"):
				var err error
				if body, contentType, err = multipartBody(rest); err != nil {
					return nil, fmt.Errorf("Unable to submit %q. %w", c.Rel, err)
				}
			case hasFile(rest):
				return nil, fmt.Errorf("Unable to submit %q. A file was given, but this control sends %s, not multipart/form-data, so it cannot take a file.", c.Rel, enc)
			case strings.HasPrefix(enc, "application/x-www-form-urlencoded"):
				form := url.Values{}
				for k, v := range rest {
					addQuery(form, k, v)
				}
				body, contentType = strings.NewReader(form.Encode()), "application/x-www-form-urlencoded"
			default:
				raw, err := json.Marshal(nest(rest))
				if err != nil {
					return nil, fmt.Errorf("Unable to submit %q. The values cannot be encoded as JSON: %w", c.Rel, err)
				}
				if enc == "" {
					enc = "application/json"
				}
				body, contentType = bytes.NewReader(raw), enc
			}
		}
	}

	req, err := http.NewRequestWithContext(ctx, method, u.String(), body)
	if err != nil {
		return nil, err
	}
	if contentType != "" {
		req.Header.Set("Content-Type", contentType)
	}
	if accept := reg.Accept(); accept != "" {
		req.Header.Set("Accept", accept)
	}
	if c.IfMatch != "" {
		req.Header.Set("If-Match", c.IfMatch)
	}
	if token != "" {
		req.Header.Set("Authorization", "Bearer "+token)
	}

	return req, nil
}

// hasFile says whether any value is a File.
func hasFile(vals map[string]any) bool {
	for _, v := range vals {
		if _, ok := v.(File); ok {
			return true
		}
	}

	return false
}

// multipartBody writes the values as multipart/form-data: a File as a file part with its name and media
// type, anything else as an ordinary form field. Keys are written in order, so the body is the same
// every time for the same values. It returns the Content-Type, which carries the boundary.
func multipartBody(vals map[string]any) (io.Reader, string, error) {
	var buf bytes.Buffer
	w := multipart.NewWriter(&buf)

	keys := make([]string, 0, len(vals))
	for k := range vals {
		keys = append(keys, k)
	}
	sort.Strings(keys)

	for _, k := range keys {
		switch v := vals[k].(type) {
		case File:
			header := textproto.MIMEHeader{}
			header.Set("Content-Disposition", mime.FormatMediaType("form-data", map[string]string{"name": k, "filename": v.Name}))
			header.Set("Content-Type", v.contentType())
			part, err := w.CreatePart(header)
			if err != nil {
				return nil, "", fmt.Errorf("The file for %s cannot be added to the form: %w", k, err)
			}
			if _, err := part.Write(v.Data); err != nil {
				return nil, "", fmt.Errorf("The file for %s cannot be added to the form: %w", k, err)
			}
		case []string:
			for _, s := range v {
				if err := w.WriteField(k, s); err != nil {
					return nil, "", err
				}
			}
		default:
			if err := w.WriteField(k, fmt.Sprint(v)); err != nil {
				return nil, "", err
			}
		}
	}
	if err := w.Close(); err != nil {
		return nil, "", err
	}

	return &buf, w.FormDataContentType(), nil
}

func addQuery(q url.Values, key string, val any) {
	switch v := val.(type) {
	case []string:
		for _, s := range v {
			q.Add(key, s)
		}
	case []any:
		for _, s := range v {
			q.Add(key, fmt.Sprint(s))
		}
	default:
		q.Set(key, fmt.Sprint(val))
	}
}
