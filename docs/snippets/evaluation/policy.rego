package example

default allow = false

allow if {
    input.user == data.admin
}

user := {"name": input.user, "admin": allow}
