package custom_builtins

zero_arg = x if {
  x = custom.zeroArgBuiltin()
}

one_arg = x if {
    x = custom.oneArgBuiltin(input.args[0])
}

one_arg_object = x if {
    x = custom.oneArgObjectBuiltin(input.args[0])
}

two_arg = x if {
    x = custom.twoArgBuiltin(input.args[0], input.args[1])
}

three_arg = x if {
    x = custom.threeArgBuiltin(input.args[0], input.args[1], input.args[2])
}

four_arg = x if {
    x = custom.fourArgBuiltin(input.args[0], input.args[1], input.args[2], input.args[3])
}

four_arg_types = x if {
    x = custom.fourArgTypesBuiltin(input.args[0], input.args[1], input.args[2], input.args[3])
}

valid_json if {
    json.is_valid("{}")
}

json_arg = x if {
    x = custom.jsonBuiltin(input.args[0])
}

memorized = [x,y,z] if {
    x = custom.memBuiltin("a", 1)
    y = custom.memBuiltin("a", 2)
    z = custom.memBuiltin("a", 1)
}

async_arg = x if {
    x = custom.asyncBuiltin(input.args[0])
}

async_context_arg = x if {
    x = custom.asyncContextBuiltin(input.args[0])
}

async_two_arg = x if {
    x = custom.asyncTwoArgBuiltin(input.args[0], input.args[1])
}

async_three_arg = x if {
    x = custom.asyncThreeArgBuiltin(input.args[0], input.args[1], input.args[2])
}

async_four_arg = x if {
    x = custom.asyncFourArgBuiltin(input.args[0], input.args[1], input.args[2], input.args[3])
}

void_arg if {
    custom.voidBuiltin(input.args[0])
}

task_arg if {
    custom.taskBuiltin(input.args[0])
}

sync_cancellation_arg = x if {
    x = custom.syncCancellationBuiltin(input.args[0])
}

async_cancellation_arg = x if {
    x = custom.asyncCancellationBuiltin(input.args[0])
}