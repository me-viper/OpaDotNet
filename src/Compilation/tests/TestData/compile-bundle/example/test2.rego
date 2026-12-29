package test2

default hello = false

hello if {
    x := input.message
    x == data.test2.world
}