package example

default hello = false

# METADATA
# entrypoint: true
hello if {
    x := input.message
    x == "world"
}