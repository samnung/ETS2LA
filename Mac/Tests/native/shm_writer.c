// Test helper that plays the game's side of a shared-memory exchange.
// Built as x86_64 so it runs under Rosetta, like the game and its plugins.
//
// Usage: shm_writer <name> <size> [probe_offset]
//
// Removes any object called <name>, creates it again with <size> bytes, writes
// float 42.5 at offset 0 and float -1.25 at offset size-4, prints "ready", and
// then every 100 ms prints the float at probe_offset and the byte after it as
// "in=<float> flag=<byte>". Exits when stdin closes or after 30 seconds, and
// removes the object on the way out.
#include <errno.h>
#include <fcntl.h>
#include <poll.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <sys/mman.h>
#include <unistd.h>

int main(int argc, char** argv)
{
    if (argc < 3) {
        fprintf(stderr, "usage: shm_writer <name> <size> [probe_offset]\n");
        return 2;
    }

    const char* name = argv[1];
    size_t size = (size_t)atol(argv[2]);
    size_t probe = argc > 3 ? (size_t)atol(argv[3]) : 4;

    // A shared-memory object can only be sized once on macOS, so always start fresh.
    shm_unlink(name);
    int fd = shm_open(name, O_CREAT | O_RDWR, 0600);
    if (fd == -1) { printf("shm_open failed: %d\n", errno); return 1; }
    if (ftruncate(fd, (off_t)size) == -1) { printf("ftruncate failed: %d\n", errno); return 1; }

    unsigned char* memory = mmap(NULL, size, PROT_READ | PROT_WRITE, MAP_SHARED, fd, 0);
    close(fd);
    if (memory == MAP_FAILED) { printf("mmap failed: %d\n", errno); return 1; }

    memset(memory, 0, size);
    float first = 42.5f, last = -1.25f;
    memcpy(memory, &first, sizeof(float));
    memcpy(memory + size - sizeof(float), &last, sizeof(float));

    setvbuf(stdout, NULL, _IOLBF, 0);
    printf("ready\n");

    for (int tick = 0; tick < 300; tick++) {
        struct pollfd in = { .fd = STDIN_FILENO, .events = POLLIN };
        if (poll(&in, 1, 100) > 0) {
            char buffer[64];
            if (read(STDIN_FILENO, buffer, sizeof(buffer)) <= 0)
                break; // stdin closed
        }

        float value;
        memcpy(&value, memory + probe, sizeof(float));
        printf("in=%f flag=%d\n", value, memory[probe + sizeof(float)]);
    }

    munmap(memory, size);
    shm_unlink(name);
    return 0;
}
