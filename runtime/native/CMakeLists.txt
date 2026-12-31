cmake_minimum_required(VERSION 3.16)
project(loveplus_animation_runtime LANGUAGES CXX)

set(CMAKE_POSITION_INDEPENDENT_CODE ON)

add_library(loveplus_animation_runtime STATIC
    src/animation_runtime.cpp
)
target_include_directories(loveplus_animation_runtime PUBLIC include)
target_compile_features(loveplus_animation_runtime PUBLIC cxx_std_17)
target_compile_options(loveplus_animation_runtime PRIVATE
    "$<$<CXX_COMPILER_ID:AppleClang,Clang,GNU>:-Wall;-Wextra;-Wpedantic;-Werror;-Wno-error=#warnings>"
)

if(CMAKE_SYSTEM_NAME STREQUAL "iOS")
    add_library(loveplus_anim STATIC
        src/animation_runtime.cpp
        src/animation_c_api.cpp
    )
else()
    add_library(loveplus_anim SHARED
        src/animation_runtime.cpp
        src/animation_c_api.cpp
    )
    target_compile_definitions(loveplus_anim PRIVATE LOVEPLUS_ANIM_BUILD_SHARED=1)
endif()
target_include_directories(loveplus_anim PUBLIC include)
target_compile_features(loveplus_anim PUBLIC cxx_std_17)
target_compile_options(loveplus_anim PRIVATE
    "$<$<CXX_COMPILER_ID:AppleClang,Clang,GNU>:-Wall;-Wextra;-Wpedantic;-Werror;-Wno-error=#warnings;-fvisibility=hidden>"
)

option(LOVEPLUS_BUILD_TESTS "Build standalone C ABI and optional corpus tests" ON)
option(LOVEPLUS_BUILD_CORPUS_TESTS "Build corpus tests requiring local extracted resource/" OFF)

if(LOVEPLUS_BUILD_TESTS AND NOT CMAKE_CROSSCOMPILING)
    enable_testing()
    add_executable(loveplus_animation_c_api_test tests/animation_c_api_test.cpp)
    target_link_libraries(loveplus_animation_c_api_test PRIVATE loveplus_anim)
    add_test(NAME loveplus_animation_c_api_test COMMAND loveplus_animation_c_api_test)

    if(LOVEPLUS_BUILD_CORPUS_TESTS)
        add_executable(loveplus_animation_runtime_test tests/animation_runtime_test.cpp)
        target_link_libraries(loveplus_animation_runtime_test PRIVATE loveplus_animation_runtime)
        get_filename_component(LOVEPLUS_WORKSPACE "${CMAKE_CURRENT_SOURCE_DIR}/../.." ABSOLUTE)
        target_compile_definitions(loveplus_animation_runtime_test PRIVATE
            LOVEPLUS_WORKSPACE="${LOVEPLUS_WORKSPACE}"
        )
        add_test(NAME loveplus_animation_runtime_test COMMAND loveplus_animation_runtime_test)
    endif()
endif()
