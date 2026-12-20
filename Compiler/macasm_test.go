package main

import (
	"os"
	"os/exec"
	"path/filepath"
	"runtime"
	"strings"
	"testing"
)

func nativeProgram(t *testing.T) string {
	t.Helper()
	source, err := os.ReadFile("examples/native.txt")
	if err != nil {
		t.Fatal(err)
	}
	asm, err := EncodeDarwinARM64Assembly(Compile(mustParse(t, string(source))))
	if err != nil {
		t.Fatal(err)
	}
	return asm
}

func TestNativeCalls(t *testing.T) {
	asm := nativeProgram(t)
	for _, part := range []string{
		"stp x29, x30", "ldp x29, x30", "str x19", "ldr x19",
		"bl _rt_read", "bl _rt_string", "bl _rt_length", "bl _rt_write", "bl _rt_finish",
		"movz x1, #3", "mul w0", "add w0",
	} {
		if !strings.Contains(asm, part) {
			t.Errorf("missing %q", part)
		}
	}
	for _, code := range [][]Instr{
		{{"LENGTH", nil}}, {{"WRITE", nil}}, {{"ST", "x"}}, {{"LD", "x"}}, {{"CALL", 0}}, {{"BLOCK", nil}},
	} {
		if _, err := EncodeDarwinARM64Assembly(code); err == nil {
			t.Errorf("accepted %v", code)
		}
	}
}

func compileNativeTest(t *testing.T, source string) string {
	t.Helper()
	cc, err := exec.LookPath("cc")
	if err != nil {
		cc, err = exec.LookPath("gcc")
	}
	if err != nil {
		t.Skip("C compiler unavailable")
	}
	exe := filepath.Join(t.TempDir(), "program")
	if runtime.GOOS == "windows" {
		exe += ".exe"
	}
	cmd := exec.Command(cc, "-std=c11", "-Wall", "-Wextra", "-Werror", source, "runtime/runtime.c", "-o", exe)
	if out, err := cmd.CombinedOutput(); err != nil {
		t.Fatalf("%v: %s", err, out)
	}
	return exe
}

func TestRuntime(t *testing.T) {
	exe := compileNativeTest(t, "runtime/tests/check.c")
	for _, input := range []string{"-2147483648, 2147483647", "-2147483648 2147483647"} {
		cmd := exec.Command(exe)
		cmd.Stdin = strings.NewReader(input)
		got, err := cmd.CombinedOutput()
		if err != nil || strings.TrimSpace(string(got)) != "-2147483648, 2147483647, 3, 0" {
			t.Fatalf("%v: %s", err, got)
		}
	}
	for _, input := range []string{"", "1", "1, bad", "1 2147483648", "1 -2147483649", "1 42oops", "1,,2"} {
		cmd := exec.Command(exe)
		cmd.Stdin = strings.NewReader(input)
		if out, err := cmd.Output(); err == nil || len(out) != 0 {
			t.Errorf("unexpected success or output for %q: %s", input, out)
		}
	}
	for _, mode := range []string{"write-string", "length-integer"} {
		if err := exec.Command(exe, mode).Run(); err == nil {
			t.Errorf("%s should fail", mode)
		}
	}
}

func TestNativeExecution(t *testing.T) {
	if runtime.GOOS != "darwin" || runtime.GOARCH != "arm64" {
		t.Skip("requires macOS ARM64")
	}
	path := filepath.Join(t.TempDir(), "example.s")
	if err := os.WriteFile(path, []byte(nativeProgram(t)), 0600); err != nil {
		t.Fatal(err)
	}
	cmd := exec.Command(compileNativeTest(t, path))
	cmd.Stdin = strings.NewReader("3, 4")
	if out, err := cmd.CombinedOutput(); err != nil || string(out) != "42, 3\n" {
		t.Fatalf("%v: %s", err, out)
	}
}
