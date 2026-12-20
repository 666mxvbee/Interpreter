#include "runtime.h"

#include <ctype.h>
#include <inttypes.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>

_Static_assert(sizeof(Value) == 8, "runtime requires 64-bit words");

static _Noreturn void fail(const char *message) {
    fprintf(stderr, "Runtime error: %s\n", message);
    exit(EXIT_FAILURE);
}

_Noreturn void rt_bad_integer(void) {
    fail("expected an integer");
}

static Value fixnum(int32_t number) {
    return ((Value)(uint32_t)number << 1) | 1;
}

Value rt_string(const unsigned char *bytes, uint64_t length) {
    if (length > INT32_MAX) fail("string too long");
    StringObject *s = malloc(sizeof(*s) + length);
    if (!s) fail("out of memory");
    s->type = SM_STRING;
    s->length = (uint32_t)length;
    if (length) memcpy(s->bytes, bytes, length);
    return (Value)s;
}

Value rt_length(Value value) {
    if (!value || (value & 1)) fail("LENGTH requires a string");
    const StringObject *s = (const StringObject *)value;
    if (s->type != SM_STRING) fail("unknown object type");
    return fixnum((int32_t)s->length);
}

Value rt_read(void) {
    static int has_previous;
    int ch;
    do { ch = getchar(); } while (isspace(ch));
    if (has_previous && ch == ',') {
        do { ch = getchar(); } while (isspace(ch));
    }
    if (ch == EOF) fail("READ requires an input value");
    int negative = ch == '-';
    if (negative || ch == '+') ch = getchar();
    if (!isdigit(ch)) fail("expected an integer");
    int64_t magnitude = 0;
    do {
        magnitude = magnitude * 10 + ch - '0';
        if (magnitude > (int64_t)INT32_MAX + negative) fail("integer out of range");
        ch = getchar();
    } while (isdigit(ch));
    if (ch == ',') ungetc(ch, stdin);
    else if (ch != EOF && !isspace(ch)) fail("invalid integer");
    has_previous = 1;
    return fixnum((int32_t)(negative ? -magnitude : magnitude));
}

static int32_t *output;
static size_t count, capacity;

void rt_write(Value value) {
    if (!(value & 1)) rt_bad_integer();
    if (count == capacity) {
        if (capacity > SIZE_MAX / sizeof(*output) / 2) fail("output too large");
        capacity = capacity ? capacity * 2 : 16;
        int32_t *next = realloc(output, capacity * sizeof(*output));
        if (!next) fail("out of memory");
        output = next;
    }
    output[count++] = (int32_t)(value >> 1);
}

void rt_finish(void) {
    for (size_t i = 0; i < count; ++i) {
        printf("%" PRId32 "%s", output[i], i + 1 == count ? "\n" : ", ");
    }
    count = 0;
}
