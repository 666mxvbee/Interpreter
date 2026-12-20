package main

import "testing"

func TestFunctionFrames(t *testing.T) {
	check(t, "recursion", compileAndRun(t, `{
  fun fib(n) {
   if (n <= 1) { return n; }
   else { return fib(n-1) + fib(n-2); }
  }
  write(fib(10));
 }`), []int{55})
	check(t, "shadowing", compileAndRun(t, `{
  var x = 10;
  { var x = 2; write(x); }
  write(x);
 }`), []int{2, 10})
}

func TestInvalidCallFrames(t *testing.T) {
	for _, code := range [][]Instr{
		{{"RET", nil}}, {{"RESULT", nil}}, {{"CALL", 0}}, {{"CALL", -1}}, {{"FUN", FunctionSpec{}}},
		{{"FUN", FunctionSpec{"missing", []string{}}}, {"CALL", 0}},
		{{"FUN", FunctionSpec{"f", []string{}}}, {"CALL", 0}, {"LABEL", "f"}},
		{{"FUN", FunctionSpec{"f", []string{}}}, {"CALL", 0}, {"LABEL", "f"}, {"LEAVE", nil}},
		{{"CONST", 12}, {"FUN", FunctionSpec{"f", []string{}}}, {"CALL", 0}, {"LABEL", "f"}, {"DROP", nil}, {"RET", nil}},
	} {
		if _, err := RunValues(code, nil); err == nil {
			t.Errorf("accepted %v", code)
		}
	}
}
