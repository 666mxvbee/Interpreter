#ifndef SM_RUNTIME_H
#define SM_RUNTIME_H

#include <stdint.h>

typedef uintptr_t Value;
enum { SM_STRING = 1 };

typedef struct {
    uint32_t type;
    uint32_t length;
    unsigned char bytes[];
} StringObject;

Value rt_read(void);
void rt_write(Value value);
void rt_finish(void);
Value rt_string(const unsigned char *bytes, uint64_t length);
Value rt_length(Value value);
_Noreturn void rt_bad_integer(void);

#endif
