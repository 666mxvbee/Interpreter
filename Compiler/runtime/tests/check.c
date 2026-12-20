#include "../runtime.h"

#include <assert.h>
#include <string.h>

int main(int argc, char **argv) {
    unsigned char data[] = {0xd0, 0xaf, 0};
    Value text = rt_string(data, sizeof(data));
    data[0] = 'x';
    const StringObject *obj = (const StringObject *)text;
    assert(!(text & 1) && obj->type == SM_STRING && obj->length == 3);
    assert(obj->bytes[0] == 0xd0 && obj->bytes[2] == 0);
    assert(rt_length(text) == 7);
    assert(rt_string(data, sizeof(data)) != text);
    if (argc == 2) {
        if (strcmp(argv[1], "write-string") == 0) rt_write(text);
        else rt_length(1);
        return 0;
    }
    rt_write(rt_read());
    rt_write(rt_read());
    rt_write(rt_length(text));
    rt_write(rt_length(rt_string(NULL, 0)));
    rt_finish();
    return 0;
}
