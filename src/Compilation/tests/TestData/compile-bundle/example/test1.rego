package test1

default hello = false

hello if {
    x := input.message
    x == data.test1.world
}