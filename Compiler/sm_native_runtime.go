//go:build smruntime && darwin && arm64 && cgo

package main

import "C"

import (
	"fmt"
	"io"
	"os"
	"strings"
	"unsafe"
)

type nativeState struct {
	pc     int
	scope  *variableScope
	stack  []Value
	input  []Value
	output []Value
}

var native nativeState

func main() {}

func nativeFail(err error) {
	if native.pc >= 0 {
		fmt.Fprintf(os.Stderr, "error: instruction %d: %v\n", native.pc, err)
	} else {
		fmt.Fprintln(os.Stderr, "error:", err)
	}
	os.Exit(1)
}

func nativeMust[T any](value T, err error) T {
	if err != nil {
		nativeFail(err)
	}
	return value
}

func nativeInput(args []string) ([]Value, error) {
	var path string
	var positional []string
	positionalOnly := false
	for i := 0; i < len(args); i++ {
		arg := args[i]
		switch {
		case !positionalOnly && arg == "--":
			positionalOnly = true
		case !positionalOnly && arg == "--input":
			if path != "" || i+1 == len(args) || args[i+1] == "" || strings.HasPrefix(args[i+1], "--") {
				return nil, fmt.Errorf("--input requires exactly one file path or -")
			}
			i++
			path = args[i]
		case !positionalOnly && strings.HasPrefix(arg, "--"):
			return nil, fmt.Errorf("unknown option %q", arg)
		default:
			positional = append(positional, arg)
		}
	}
	return readInputValues(path, positional, os.Stdin)
}

func (s *nativeState) push(value Value) {
	s.stack = append(s.stack, value)
}

func (s *nativeState) pop() Value {
	if len(s.stack) == 0 {
		nativeFail(fmt.Errorf("stack is empty"))
	}
	last := len(s.stack) - 1
	value := s.stack[last]
	s.stack[last] = nil
	s.stack = s.stack[:last]
	return value
}

func (s *nativeState) elements(count int) []Value {
	if count < 0 || count > len(s.stack) {
		nativeFail(fmt.Errorf("invalid element count or exhausted stack"))
	}
	start := len(s.stack) - count
	elements := append([]Value(nil), s.stack[start:]...)
	for i := start; i < len(s.stack); i++ {
		s.stack[i] = nil
	}
	s.stack = s.stack[:start]
	return elements
}

//export sm_init
func sm_init(argc C.int, argv **C.char) {
	native = nativeState{pc: -1, scope: newVariableScope(nil)}
	var args []string
	if argc > 1 {
		for _, arg := range unsafe.Slice(argv, int(argc))[1:] {
			args = append(args, C.GoString(arg))
		}
	}
	native.input = nativeMust(nativeInput(args))
}

//export sm_finish
func sm_finish() {
	native.pc = -1
	text := nativeMust(FormatOutput(native.output))
	if _, err := io.WriteString(os.Stdout, text); err != nil {
		nativeFail(err)
	}
	native = nativeState{pc: -1}
}

//export sm_pc
func sm_pc(pc C.int) {
	native.pc = int(pc)
}

//export sm_const
func sm_const(number C.int) {
	native.push(IntegerValue(number))
}

//export sm_string
func sm_string(text *C.char, length C.int) {
	if length < 0 {
		nativeFail(fmt.Errorf("negative string length"))
	}
	native.push(&StringValue{Bytes: C.GoBytes(unsafe.Pointer(text), length)})
}

//export sm_array
func sm_array(count C.int) {
	native.push(&ArrayValue{Elements: native.elements(int(count))})
}

//export sm_sexp
func sm_sexp(tag *C.char, count C.int) {
	native.push(&SExpressionValue{Name: C.GoString(tag), Arguments: native.elements(int(count))})
}

//export sm_load
func sm_load(key *C.char) {
	name := C.GoString(key)
	value, ok := native.scope.bindingScope(name).variables[name]
	if !ok {
		nativeFail(fmt.Errorf("LD: variable %s is not defined", name))
	}
	native.push(value)
}

//export sm_store
func sm_store(key *C.char) {
	native.scope.store(C.GoString(key), native.pop())
}

//export sm_binop
func sm_binop(op *C.char) {
	right := native.pop()
	left := native.pop()
	native.push(nativeMust(binaryValue(C.GoString(op), left, right)))
}

//export sm_test
func sm_test(kind *C.char) {
	check := nativeMust(parsePatternCheck(C.GoString(kind)))
	native.push(IntegerValue(boolToInt(check.matches(native.pop()))))
}

//export sm_testtag
func sm_testtag(tag *C.char, count C.int) {
	check := patternCheck{kind: "tag", name: C.GoString(tag), length: int(count)}
	native.push(IntegerValue(boolToInt(check.matches(native.pop()))))
}

//export sm_popint
func sm_popint() C.int {
	return C.int(nativeMust(asInteger(native.pop())))
}

//export sm_dup
func sm_dup() {
	if len(native.stack) == 0 {
		nativeFail(fmt.Errorf("DUP: stack is empty"))
	}
	native.push(native.stack[len(native.stack)-1])
}

//export sm_drop
func sm_drop() {
	native.pop()
}

//export sm_scope
func sm_scope() {
	native.scope = newVariableScope(native.scope)
}

//export sm_enter
func sm_enter() {
	if !native.scope.initializing {
		nativeFail(fmt.Errorf("ENTER requires a scope being initialized"))
	}
	native.scope.initializing = false
}

//export sm_leave
func sm_leave() {
	if native.scope.parent == nil {
		nativeFail(fmt.Errorf("LEAVE requires a local scope"))
	}
	native.scope = native.scope.parent
}

//export sm_mf
func sm_mf() {
	text, err := formatValue(native.pop())
	if err != nil {
		nativeFail(fmt.Errorf("match failure: %w", err))
	}
	nativeFail(fmt.Errorf("match failure on %s", text))
}

//export sm_read
func sm_read() {
	if len(native.input) == 0 {
		nativeFail(fmt.Errorf("READ: not enough input values"))
	}
	native.push(native.input[0])
	native.input[0] = nil
	native.input = native.input[1:]
}

//export sm_write
func sm_write() {
	native.output = append(native.output, native.pop())
}

//export sm_length
func sm_length() {
	length := nativeMust(valueLength(native.pop()))
	if err := validateInteger(length); err != nil {
		nativeFail(err)
	}
	native.push(IntegerValue(length))
}

//export sm_elem
func sm_elem() {
	index := nativeMust(asInteger(native.pop()))
	native.push(nativeMust(getElement(native.pop(), index)))
}

//export sm_set
func sm_set() {
	value := native.pop()
	index := nativeMust(asInteger(native.pop()))
	if err := setElement(native.pop(), index, value); err != nil {
		nativeFail(err)
	}
}
