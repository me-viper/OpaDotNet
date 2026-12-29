# METADATA
# entrypoint: true
package reasons

deny contains {"reason": "Only GET requests are allowed"} if {
    input.method != "GET"
}
