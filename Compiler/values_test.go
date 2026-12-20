package main

import "testing"

func TestMixedTypesAreUnequalEvenInConstructors(t *testing.T) {
	left := &SExpressionValue{Name: "A", Arguments: []Value{IntegerValue(1)}}
	right := &SExpressionValue{Name: "A", Arguments: []Value{&StringValue{Bytes: []byte("1")}}}
	for op, expected := range map[string]IntegerValue{"==": 0, "!=": 1} {
		got, err := binaryValue(op, left, right)
		if err != nil || got != expected {
			t.Fatalf("%s returned %v, %v, want %v", op, got, err, expected)
		}
	}
	if _, err := binaryValue("<", left, right); err == nil {
		t.Fatal("expected mixed-type ordering to fail")
	}
	left.Arguments[0] = left
	if _, err := binaryValue("!=", left, left); err == nil {
		t.Fatal("expected cyclic comparison to fail")
	}
}

func TestConcatenationCopiesRawBytes(t *testing.T) {
	original := &StringValue{Bytes: []byte{255}}
	result, err := binaryValue("+", original, IntegerValue(3))
	if err != nil {
		t.Fatal(err)
	}
	original.Bytes[0] = 'a'
	text, ok := result.(*StringValue)
	if !ok || string(text.Bytes) != "\xff3" {
		t.Fatalf("expected an independent copy of the bytes, got %v", result)
	}
}

func TestStringOutputReplacesInvalidUTF8Subparts(t *testing.T) {
	cases := []struct {
		name string
		data []byte
		want string
	}{
		{"valid", []byte("Я😀�"), "Я😀�"},
		{"adjacent invalid bytes", []byte{0xFF, 0xFF, 'c'}, "��c"},
		{"truncated prefix", []byte{0xE2, 0x82}, "�"},
		{"prefix before ASCII", []byte{0xE2, 0x82, 'a'}, "�a"},
		{"overlong sequence", []byte{0xE0, 0x80, 0x80}, "���"},
		{"surrogate sequence", []byte{0xED, 0xA0, 0x80}, "���"},
		{"out of range", []byte{0xF4, 0x90, 0x80, 0x80}, "����"},
		{"truncated four bytes", []byte{0xF0, 0x90, 0x80}, "�"},
	}
	for _, c := range cases {
		t.Run(c.name, func(t *testing.T) {
			got, err := FormatOutput([]Value{&StringValue{Bytes: c.data}})
			if err != nil {
				t.Fatal(err)
			}
			if want := "\"" + c.want + "\"\n"; got != want {
				t.Errorf("got %q, want %q", got, want)
			}
		})
	}
}
