cmake_minimum_required(VERSION 3.16)
project(loveplus_animation_runtime LANGUAGES CXX)

add_library(loveplus_animation_runtime STATIC
    src/animation_runtime.cpp
)
target_include_directories(loveplus_animation_runtime PUBLIC include)
target_compile_features(loveplus_animation_runtime PUBLIC cxx_std_17)
target_compile_options(loveplus_animation_runtime PRIVATE
    $<$<CXX_COMPILER_ID:AppleClang,Clang,GNU>:-Wall;-Wextra;-Wpedantic;-Werror>
)

option(LOVEPLUS_BUILD_TESTS "Build tests against the extracted LovePlus+ corpus" ON)
if(LOVEPLUS_BUILD_TESTS)
    enable_testing()
    add_executable(loveplus_animation_runtime_test tests/animation_runtime_test.cpp)
    target_link_libraries(loveplus_animation_runtime_test PRIVATE loveplus_animation_runtime)
    get_filename_component(LOVEPLUS_WORKSPACE "${CMAKE_CURRENT_SOURCE_DIR}/../.." ABSOLUTE)
    target_compile_definitions(loveplus_animation_runtime_test PRIVATE
        LOVEPLUS_WORKSPACE="${LOVEPLUS_WORKSPACE}"
    )
    add_test(NAME loveplus_animation_runtime_test COMMAND loveplus_animation_runtime_test)
endif()
